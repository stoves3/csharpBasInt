using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.sourceSample;

namespace stoves3.basInt.web.Services
{
    public record ExportArchiveEntry(string FileName, byte[] Bytes, DateTime CreatedUtc, string ContentType = "application/zip");

    public class ExportArchiveStore
    {
        private readonly ConcurrentDictionary<string, ExportArchiveEntry> _items = new();

        public string Store(string fileName, byte[] bytes, string contentType = "application/zip")
        {
            var cutoff = DateTime.UtcNow.AddMinutes(-30);
            foreach (var kv in _items)
            {
                if (kv.Value.CreatedUtc < cutoff) _items.TryRemove(kv.Key, out _);
            }

            string id = Guid.NewGuid().ToString("N");
            _items[id] = new ExportArchiveEntry(fileName, bytes, DateTime.UtcNow, contentType);
            return id;
        }

        public bool TryGet(string id, out ExportArchiveEntry entry) => _items.TryGetValue(id, out entry);
    }

    public class RuntimeLogEntry
    {
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
        public string Category { get; init; } = "SYS";
        public string Message { get; init; } = string.Empty;
    }

    /// <summary>
    /// Scoped per-browser-circuit QBasic Studio session coordinating the VirtualScreenBuffer,
    /// VirtualFileSystem, SystemConfig, PC Speaker events, Program Catalog (built-in + uploaded/ZIP),
    /// C# Transpiler, and Pausable Interpreter.
    /// </summary>
    public class WebQBasicSession : IQBasicHost, IAudioSink, IDisposable
    {
        private readonly ExportArchiveStore _exportStore;
        private readonly ConcurrentQueue<string> _keyQueue = new();
        private readonly object _inputLock = new();
        private TaskCompletionSource<string> _pendingLineTcs;
        private readonly StringBuilder _currentInputLine = new();
        private CancellationTokenSource _runCts;
        private Task _runTask;

        public VirtualScreenBuffer Screen { get; } = new(80, 25);
        public VirtualFileSystem FileSystem { get; } = new();
        public SystemConfig Config { get; } = new();
        public PcSpeakerState Speaker { get; } = new();
        public PcMemoryMap Memory { get; } = new();
        public VirtualMouseState Mouse { get; } = new();
        public VirtualDosShell InteractiveShell { get; } = new();
        public List<string> ShellTranscript { get; } = new();
        public List<string> ShellCommandHistory { get; } = new();
        public bool ShellTranscriptInitialized { get; set; }

        public List<ConvertedProgramEntry> ProgramCatalog { get; } = new();
        public ConvertedProgramEntry ActiveCatalogEntry { get; private set; }
        public string ActiveProgramId => ActiveCatalogEntry?.Id ?? string.Empty;

        public QBasicProgram CurrentProgram { get; private set; }
        public TranspileResult CurrentTranspile { get; private set; }
        public QBasicInterpreter Interpreter { get; private set; }
        public List<RuntimeLogEntry> Logs { get; } = new();
        public IReadOnlyList<QuickKeyBinding> DetectedQuickKeys { get; private set; } = InkeyInputAnalyzer.DefaultQuickKeys;
        public bool HasSourceZip => ActiveCatalogEntry?.SourceZipBytes is { Length: > 0 };
        public string SourceZipFileName => ActiveCatalogEntry?.SourceZipFileName;
        public string ActiveCrtScaleLabel { get; set; } = "2x";

        public bool IsImporting { get; private set; }
        public ImportProgressReport CurrentImportProgress { get; private set; }

        public bool IsWaitingForLineInput
        {
            get { lock (_inputLock) return _pendingLineTcs != null; }
        }

        public string PendingLineText
        {
            get { lock (_inputLock) return _currentInputLine.ToString(); }
        }

        public event Action UiChanged;
        public event Func<SpeakerToneEvent, Task> SpeakerToneRequested;
        public event Func<byte[], int, Task> PcmRequested;
        public event Func<Task> PcmStopRequested;
        public event Func<MidiSequence, Task> MidiRequested;
        public event Func<Task> MidiStopRequested;
        public IAudioSink AudioSink => this;

        public WebQBasicSession(ExportArchiveStore exportStore)
        {
            _exportStore = exportStore;

            // Populate catalog with built-in samples (starting with CRAZYKNT.BAS)
            foreach (var sample in SamplePrograms.GetBuiltInSamples())
            {
                var parsed = QBasicParser.Parse(sample.SourceCode, sample.FileName);
                var transpiled = QBasicToCSharpTranspiler.Transpile(parsed);
                ProgramCatalog.Add(new ConvertedProgramEntry
                {
                    Id = "builtin:" + sample.FileName.ToUpperInvariant(),
                    FileName = sample.FileName.ToUpperInvariant(),
                    Title = sample.Title,
                    SourceOrigin = "Built-in",
                    DosPath = $"C:\\QBASIC\\{sample.FileName.ToUpperInvariant()}",
                    SourceCode = sample.SourceCode,
                    OriginalSourceBytes = stoves3.basInt.csharp.basFuncs.QBasicLibrary.StringToFixedBytes(sample.SourceCode, sample.SourceCode?.Length ?? 0),
                    Program = parsed,
                    Transpiled = transpiled
                });
            }

            // Mount default CRAZYKNT.BAS and README onto C:\QBASIC
            var crazy = ProgramCatalog[0];
            FileSystem.WriteTextFile("C:\\QBASIC\\CRAZYKNT.BAS", crazy.SourceCode, "Program");
            FileSystem.WriteTextFile("C:\\QBASIC\\README.TXT", "CRAZY KNIGHT (1995) — QBasic 1.1 Text Adventure\r\nMounted on C:\\QBASIC\\ by csharpBasInt.\r\n", "Data");

            Screen.Changed += NotifyChanged;
            FileSystem.Changed += NotifyChanged;

            ActivateCatalogEntry(crazy, mountToDrive: false);
        }

        public bool SelectProgramById(string id)
        {
            var entry = ProgramCatalog.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (entry == null) return false;
            ActivateCatalogEntry(entry, mountToDrive: entry.SourceOrigin == "Built-in");
            return true;
        }

        public void ActivateCatalogEntry(ConvertedProgramEntry entry, bool mountToDrive = false)
        {
            if (entry == null) return;
            StopExecution();
            ActivateCatalogEntryCore(entry, mountToDrive);
        }

        public async Task ActivateCatalogEntryAsync(ConvertedProgramEntry entry, bool mountToDrive = false)
        {
            if (entry == null) return;
            await StopExecutionAsync();
            ActivateCatalogEntryCore(entry, mountToDrive);
        }

        private void ActivateCatalogEntryCore(ConvertedProgramEntry entry, bool mountToDrive)
        {
            if (mountToDrive && !string.IsNullOrEmpty(entry.SourceCode))
            {
                string targetPath = !string.IsNullOrEmpty(entry.DosPath)
                    ? entry.DosPath
                    : $"{FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}\\{entry.FileName}";
                FileSystem.WriteTextFile(targetPath, entry.SourceCode, "Program");
            }

            if (Interpreter != null)
            {
                Interpreter.StateChanged -= NotifyChanged;
            }

            ActiveCatalogEntry = entry;
            CurrentProgram = entry.Program ?? QBasicParser.Parse(entry.SourceCode, entry.FileName, new VfsBasSourceResolver(FileSystem));
            CurrentTranspile = entry.Transpiled ?? QBasicToCSharpTranspiler.Transpile(CurrentProgram);
            DetectedQuickKeys = InkeyInputAnalyzer.Analyze(CurrentProgram);
            var interp = new QBasicInterpreter(CurrentProgram, this, CurrentTranspile.BasToCSharpLineMap);
            interp.StateChanged += NotifyChanged;
            Interpreter = interp;

            Screen.SetScreenMode(0, forceReset: true);
            Screen.SetColor(11, 0);
            Screen.Locate(2, 4);
            Screen.WriteText($"csharpBasInt Virtual PC — {Config.ActiveCpu.Name}", true);
            Screen.SetColor(7, 0);
            Screen.Locate(4, 4);
            Screen.WriteText($"Loaded: {CurrentProgram.Name} ({CurrentProgram.SourceLines.Length} BAS -> {CurrentTranspile.CSharpLines.Length} C# lines)", true);
            Screen.Locate(5, 4);
            Screen.WriteText($"Subroutines: {CurrentProgram.Procedures.Count}   Drive: {FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}   [{entry.SourceOrigin}]", true);
            Screen.SetColor(14, 0);
            Screen.Locate(7, 4);
            Screen.WriteText("Press [Run] to start, or hover tokens in the BAS pane for QBasic help.", true);

            LogEvent($"Active program: {entry.FileName} ({CurrentProgram.SourceLines.Length} BAS -> {CurrentTranspile.CSharpLines.Length} C# lines).");
            NotifyChanged();
        }

        public void LoadProgram(string fileName, string sourceText, bool mountToDrive = true, string sourceOrigin = "Uploaded")
        {
            string safeName = string.IsNullOrWhiteSpace(fileName) ? "UNTITLED.BAS" : Path.GetFileName(fileName).ToUpperInvariant();
            if (!safeName.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase)) safeName += ".BAS";

            string dosPath = $"{FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}\\{safeName}";
            if (mountToDrive)
            {
                FileSystem.WriteTextFile(dosPath, sourceText, "Program");
            }

            var parsed = QBasicParser.Parse(sourceText, safeName, new VfsBasSourceResolver(FileSystem));
            var transpiled = QBasicToCSharpTranspiler.Transpile(parsed);

            var entry = new ConvertedProgramEntry
            {
                FileName = safeName,
                Title = $"{Path.GetFileNameWithoutExtension(safeName)} ({sourceOrigin})",
                SourceOrigin = sourceOrigin,
                DosPath = dosPath,
                SourceCode = sourceText,
                OriginalSourceBytes = stoves3.basInt.csharp.basFuncs.QBasicLibrary.StringToFixedBytes(sourceText, sourceText?.Length ?? 0),
                Program = parsed,
                Transpiled = transpiled
            };

            RegisterOrUpdateCatalogEntry(entry);
            ActivateCatalogEntry(entry, mountToDrive: false);
        }

        /// <summary>
        /// Applies user edits to the active .BAS source (e.g. edited literal strings in the BAS code viewer),
        /// re-parses the AST, re-transpiles to .NET C#, updates the active catalog entry and virtual disk file,
        /// and prepares a fresh interpreter ready to run.
        /// </summary>
        public void ApplyEditedSourceAndRetranspile(string updatedSourceText)
        {
            if (ActiveCatalogEntry == null || updatedSourceText == null) return;
            StopExecution();

            string fileName = ActiveCatalogEntry.FileName;
            var parsed = QBasicParser.Parse(updatedSourceText, fileName, new VfsBasSourceResolver(FileSystem));
            var transpiled = QBasicToCSharpTranspiler.Transpile(parsed);

            var updatedEntry = new ConvertedProgramEntry
            {
                Id = ActiveCatalogEntry.Id,
                FileName = fileName,
                Title = ActiveCatalogEntry.Title.Contains("(Edited)") ? ActiveCatalogEntry.Title : $"{ActiveCatalogEntry.Title} (Edited)",
                SourceOrigin = ActiveCatalogEntry.SourceOrigin,
                DosPath = ActiveCatalogEntry.DosPath,
                SourceCode = updatedSourceText,
                MountedAssetPaths = ActiveCatalogEntry.MountedAssetPaths,
                OriginalSourceBytes = ActiveCatalogEntry.OriginalSourceBytes,
                SourceZipFileName = ActiveCatalogEntry.SourceZipFileName,
                SourceZipBytes = ActiveCatalogEntry.SourceZipBytes,
                WasDecodedFromBinary = ActiveCatalogEntry.WasDecodedFromBinary,
                BinaryFormatLabel = ActiveCatalogEntry.BinaryFormatLabel,
                Program = parsed,
                Transpiled = transpiled
            };

            RegisterOrUpdateCatalogEntry(updatedEntry);
            if (!string.IsNullOrEmpty(updatedEntry.DosPath))
            {
                FileSystem.WriteTextFile(updatedEntry.DosPath, updatedSourceText, "Program");
            }
            ActivateCatalogEntry(updatedEntry, mountToDrive: false);
            LogEvent($"Re-transpiled {fileName} ({parsed.SourceLines.Length} BAS -> {transpiled.CSharpLines.Length} C# lines).");
        }

        /// <summary>
        /// Imports one or more uploaded files (.BAS, companion assets, or .ZIP packages),
        /// emitting visible progress updates, adding each converted .BAS program to ProgramCatalog,
        /// and activating the primary converted program so it is immediately inspectable and playable.
        /// </summary>
        public async Task<PackageImportResult> ImportUploadedFilesAsync(
            IReadOnlyList<RawUploadedFile> uploads,
            Func<ImportProgressReport, Task> onProgressAsync = null,
            bool activatePrimary = true,
            CancellationToken cancellationToken = default)
        {
            IsImporting = true;
            CurrentImportProgress = new ImportProgressReport
            {
                Percent = 2,
                Stage = "Starting upload",
                Detail = $"Preparing {uploads?.Count ?? 0} file(s)...",
                TotalFiles = uploads?.Count ?? 0
            };
            NotifyChanged();
            if (onProgressAsync != null) await onProgressAsync(CurrentImportProgress);

            try
            {
                var progress = new SyncProgress<ImportProgressReport>(report =>
                {
                    CurrentImportProgress = report;
                    NotifyChanged();
                });

                async Task YieldAndPushAsync()
                {
                    if (onProgressAsync != null && CurrentImportProgress != null)
                    {
                        await onProgressAsync(CurrentImportProgress);
                    }
                    await Task.Delay(35, cancellationToken);
                }

                var result = await BasPackageImporter.ImportAsync(uploads, FileSystem, progress, YieldAndPushAsync, cancellationToken);

                foreach (var imported in result.ImportedPrograms)
                {
                    RegisterOrUpdateCatalogEntry(imported);
                    if (imported.WasDecodedFromBinary)
                    {
                        LogEvent($"Decoded {imported.FileName} from {imported.BinaryFormatLabel} to readable QBasic text.");
                    }
                }

                if (activatePrimary && result.PrimaryProgram != null)
                {
                    ActivateCatalogEntry(result.PrimaryProgram, mountToDrive: false);
                }
                else if (!activatePrimary && (result.MountedAssetPaths.Count > 0 || result.ImportedPrograms.Count > 0))
                {
                    LogEvent($"Mounted {result.MountedAssetPaths.Count} file(s) to virtual disk" +
                             (result.ImportedPrograms.Count > 0 ? $" and added {result.ImportedPrograms.Count} .BAS program(s) to the program list." : "."));
                }

                foreach (var warn in result.Warnings)
                {
                    LogEvent($"Import warning: {warn}");
                }

                if (onProgressAsync != null && CurrentImportProgress != null)
                {
                    await onProgressAsync(CurrentImportProgress);
                }

                return result;
            }
            finally
            {
                IsImporting = false;
                NotifyChanged();
            }
        }

        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;
            public SyncProgress(Action<T> handler) => _handler = handler;
            public void Report(T value) => _handler(value);
        }

        private void RegisterOrUpdateCatalogEntry(ConvertedProgramEntry entry)
        {
            // Keep built-in entries intact; replace existing uploaded entry only if same DOS path & origin
            int existingIdx = ProgramCatalog.FindIndex(p =>
                p.SourceOrigin != "Built-in" &&
                p.DosPath.Equals(entry.DosPath, StringComparison.OrdinalIgnoreCase));

            if (existingIdx >= 0)
            {
                ProgramCatalog[existingIdx] = entry;
            }
            else
            {
                ProgramCatalog.Add(entry);
            }
        }

        private long _runGeneration;

        public void StartRun()
        {
            if (Interpreter == null) return;

            if (Interpreter.Status == ExecutionStatus.Paused)
            {
                Interpreter.Resume();
                LogEvent("Execution resumed.");
                NotifyChanged();
                return;
            }

            var prevTask = StopExecutionInternal(notify: false);
            LaunchInterpreterRun(prevTask, startPaused: false);
        }

        public async Task StartRunAsync()
        {
            if (Interpreter == null) return;

            if (Interpreter.Status == ExecutionStatus.Paused)
            {
                Interpreter.Resume();
                LogEvent("Execution resumed.");
                NotifyChanged();
                return;
            }

            await StopExecutionAsync();
            LaunchInterpreterRun(_runTask, startPaused: false);
        }

        private void LaunchInterpreterRun(Task prevTask, bool startPaused)
        {
            var interpreter = Interpreter;
            var programName = CurrentProgram?.Name ?? "PROGRAM.BAS";
            if (interpreter == null) return;

            while (_keyQueue.TryDequeue(out _)) { }
            var cts = new CancellationTokenSource();
            var ct = cts.Token;
            long runGen = Interlocked.Increment(ref _runGeneration);
            _runCts = cts;

            if (startPaused)
            {
                interpreter.Pause();
            }
            else
            {
                LogEvent($"Running {programName} on {Config.ActiveCpu.Name} ({Config.ActiveMonitor.Adapter})...");
            }

            _runTask = Task.Run(async () =>
            {
                if (prevTask != null)
                {
                    try { await prevTask.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
                }

                if (ct.IsCancellationRequested || runGen != Volatile.Read(ref _runGeneration))
                {
                    try { cts.Dispose(); } catch { }
                    return;
                }

                try
                {
                    await interpreter.RunAsync(ct);
                }
                finally
                {
                    if (ReferenceEquals(_runCts, cts))
                    {
                        _runCts = null;
                    }
                    try { cts.Dispose(); } catch { }
                    if (runGen == Volatile.Read(ref _runGeneration))
                    {
                        NotifyChanged();
                    }
                }
            }, CancellationToken.None);
            NotifyChanged();
        }

        public void PauseExecution()
        {
            if (Interpreter == null) return;
            Interpreter.Pause();
            LogEvent($"Paused at BAS line {Interpreter.CurrentBasLine} (C# line {Interpreter.CurrentCSharpLine}).");
            NotifyChanged();
        }

        public void StepExecution()
        {
            if (Interpreter == null) return;
            if (Interpreter.Status == ExecutionStatus.Ready || Interpreter.Status == ExecutionStatus.Completed || Interpreter.Status == ExecutionStatus.Error)
            {
                var prevTask = StopExecutionInternal(notify: false);
                LaunchInterpreterRun(prevTask, startPaused: true);
                return;
            }

            Interpreter.StepOver();
            NotifyChanged();
        }

        public bool TrySetLiveVariable(string name, string scope, string rawValue, out string errorMessage)
        {
            errorMessage = null;
            if (Interpreter == null)
            {
                errorMessage = "No active program session.";
                return false;
            }
            bool ok = Interpreter.TrySetLiveVariable(name, scope, rawValue, out errorMessage);
            if (ok)
            {
                LogEvent($"Updated variable {name} ({scope}) to {rawValue}.");
                NotifyChanged();
            }
            return ok;
        }

        public bool TrySetNextExecutionLine(int targetLine, out int resolvedBasLine, out string errorMessage)
        {
            resolvedBasLine = 0;
            errorMessage = null;
            if (Interpreter == null)
            {
                errorMessage = "No active program session.";
                return false;
            }
            bool ok = Interpreter.TrySetNextLine(targetLine, out resolvedBasLine, out errorMessage);
            if (ok)
            {
                LogEvent($"Next execution line set to BAS line {resolvedBasLine} (C# line {Interpreter.CurrentCSharpLine}).");
                NotifyChanged();
            }
            return ok;
        }

        public void StopExecution()
        {
            StopExecutionInternal(notify: true);
        }

        public async Task StopExecutionAsync(int timeoutMs = 1000)
        {
            var prevTask = StopExecutionInternal(notify: false);
            if (prevTask != null && !prevTask.IsCompleted)
            {
                try { await prevTask.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs)); } catch { }
            }
            NotifyChanged();
        }

        private Task StopExecutionInternal(bool notify)
        {
            Interlocked.Increment(ref _runGeneration);
            var oldTask = _runTask;
            var oldCts = _runCts;
            _runCts = null;

            try
            {
                oldCts?.Cancel();
                lock (_inputLock)
                {
                    _pendingLineTcs?.TrySetCanceled();
                    _pendingLineTcs = null;
                    _currentInputLine.Clear();
                }
                Interpreter?.Resume();
                Memory?.Audio?.MidiStop();
                StopMidi();
                StopPcm();
            }
            catch { }

            if (oldCts != null && (oldTask == null || oldTask.IsCompleted))
            {
                try { oldCts.Dispose(); } catch { }
            }

            if (notify) NotifyChanged();
            return oldTask;
        }

        private volatile int _shiftFlags;
        public int KeyboardShiftStatus => _shiftFlags;

        public void UpdateKeyModifiers(bool shift, bool ctrl, bool alt)
        {
            int flags = 0;
            if (shift) flags |= 3;
            if (ctrl) flags |= 4;
            if (alt) flags |= 8;
            _shiftFlags = flags;
        }

        public void SendKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return;

            lock (_inputLock)
            {
                if (_pendingLineTcs != null)
                {
                    if (key == "\r" || key == "\n" || key == "Enter")
                    {
                        string submitted = _currentInputLine.ToString();
                        _currentInputLine.Clear();
                        Screen.WriteText(string.Empty, appendNewLine: true);
                        var tcs = _pendingLineTcs;
                        _pendingLineTcs = null;
                        tcs.TrySetResult(submitted);
                        NotifyChanged();
                        return;
                    }
                    if (key == "Backspace" || key == "\b")
                    {
                        if (_currentInputLine.Length > 0)
                        {
                            _currentInputLine.Length--;
                            Screen.WriteText("\b", appendNewLine: false);
                        }
                        NotifyChanged();
                        return;
                    }
                    if (key.Length == 1 && !char.IsControl(key[0]))
                    {
                        string effective = Memory.IsCapsLockOn ? key.ToUpperInvariant() : key;
                        _currentInputLine.Append(effective);
                        Screen.WriteText(effective, appendNewLine: false);
                        NotifyChanged();
                    }
                    return;
                }
            }

            // Map browser keys to authentic QBasic INKEY$ codes (including 2-byte CHR$(0) scan codes!)
            string mapped = key switch
            {
                "Enter" or "Return" => "\r",
                "Space" or "Spacebar" or " " => " ",
                "Escape" or "Esc" => "\x1B",
                "Backspace" => "\b",
                "Tab" => "\t",
                "ArrowUp" or "Up" => "\0H",
                "ArrowDown" or "Down" => "\0P",
                "ArrowLeft" or "Left" => "\0K",
                "ArrowRight" or "Right" => "\0M",
                "Home" => "\0G",
                "End" => "\0O",
                "PageUp" => "\0I",
                "PageDown" => "\0Q",
                "Delete" or "Del" => "\0S",
                "Insert" or "Ins" => "\0R",
                "F1" => "\0;",
                "F2" => "\0<",
                "F3" => "\0=",
                "F4" => "\0>",
                "F5" => "\0?",
                "F6" => "\0@",
                "F7" => "\0A",
                "F8" => "\0B",
                "F9" => "\0C",
                "F10" => "\0D",
                "AltQ" => "\0\x10",
                _ => key
            };

            if (mapped.Length == 1 || (mapped.Length == 2 && mapped[0] == '\0'))
            {
                _keyQueue.Enqueue(mapped);
            }
        }

        public void SendKeyWithModifiers(string key, bool altKey)
        {
            if (altKey && !string.IsNullOrEmpty(key) && key.Length == 1)
            {
                int altScan = char.ToUpperInvariant(key[0]) switch
                {
                    'Q' => 16, 'W' => 17, 'E' => 18, 'R' => 19, 'T' => 20, 'Y' => 21, 'U' => 22, 'I' => 23, 'O' => 24, 'P' => 25,
                    'A' => 30, 'S' => 31, 'D' => 32, 'F' => 33, 'G' => 34, 'H' => 35, 'J' => 36, 'K' => 37, 'L' => 38,
                    'Z' => 44, 'X' => 45, 'C' => 46, 'V' => 47, 'B' => 48, 'N' => 49, 'M' => 50,
                    _ => 0
                };
                if (altScan > 0)
                {
                    _keyQueue.Enqueue("\0" + (char)altScan);
                    return;
                }
            }
            SendKey(key);
        }

        public void SendCharCode(int code)
        {
            int normalized = ((code % 256) + 256) % 256;
            if (normalized is 13 or 10)
            {
                SendKey("\r");
                return;
            }
            if (normalized == 8)
            {
                SendKey("\b");
                return;
            }

            char ch = normalized < 128 ? (char)normalized : Cp437.ByteToUnicode((byte)normalized);
            string mapped = ch.ToString();

            lock (_inputLock)
            {
                if (_pendingLineTcs != null)
                {
                    if (normalized >= 32)
                    {
                        _currentInputLine.Append(ch);
                        Screen.WriteText(mapped, appendNewLine: false);
                        NotifyChanged();
                    }
                    return;
                }
            }

            _keyQueue.Enqueue(mapped);
        }

        public bool TryResolveBasProgram(string programName, out string resolvedName, out string sourceText)
        {
            string bare = Path.GetFileName(programName.Replace('\\', '/'));
            string withExt = bare.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase) ? bare : bare + ".BAS";

            var match = ProgramCatalog.FirstOrDefault(p =>
                p.FileName.Equals(withExt, StringComparison.OrdinalIgnoreCase) ||
                p.FileName.Equals(bare, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                resolvedName = match.FileName;
                sourceText = match.SourceCode;
                return true;
            }

            if (FileSystem.TryGetFile(withExt, out var vfsEntry) || FileSystem.TryGetFile(bare, out vfsEntry))
            {
                resolvedName = vfsEntry.FileName;
                sourceText = Cp437.DecodeBasBytes(vfsEntry.Content);
                return true;
            }

            resolvedName = null;
            sourceText = null;
            return false;
        }

        public void OnProgramChained(string programName, string sourceText)
        {
            var existing = ProgramCatalog.FirstOrDefault(p => p.FileName.Equals(programName, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                ActiveCatalogEntry = existing;
                CurrentProgram = existing.Program;
                CurrentTranspile = existing.Transpiled;
            }
            else
            {
                var parsed = QBasicParser.Parse(sourceText, programName, new VfsBasSourceResolver(FileSystem));
                var transpiled = QBasicToCSharpTranspiler.Transpile(parsed);
                var entry = new ConvertedProgramEntry
                {
                    FileName = programName.ToUpperInvariant(),
                    Title = $"{Path.GetFileNameWithoutExtension(programName)} (Chained)",
                    SourceOrigin = "Chained",
                    DosPath = $"{FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}\\{programName.ToUpperInvariant()}",
                    SourceCode = sourceText,
                    Program = parsed,
                    Transpiled = transpiled
                };
                RegisterOrUpdateCatalogEntry(entry);
                ActiveCatalogEntry = entry;
                CurrentProgram = parsed;
                CurrentTranspile = transpiled;
            }
            NotifyChanged();
        }

        public void SubmitLineInput(string line)
        {
            string effectiveLine = Memory.IsCapsLockOn && !string.IsNullOrEmpty(line)
                ? line.ToUpperInvariant()
                : (line ?? string.Empty);
            lock (_inputLock)
            {
                if (_pendingLineTcs != null)
                {
                    Screen.WriteText(effectiveLine, appendNewLine: true);
                    _currentInputLine.Clear();
                    var tcs = _pendingLineTcs;
                    _pendingLineTcs = null;
                    tcs.TrySetResult(effectiveLine);
                    NotifyChanged();
                    return;
                }
            }

            foreach (char ch in effectiveLine)
            {
                _keyQueue.Enqueue(ch.ToString());
            }
        }

        public void UpdateMouseState(double normX, double normY, int buttonsMask)
        {
            Mouse.SetFromNormalized(normX, normY, Screen.PixelWidth, Screen.PixelHeight);
            Mouse.SetButtonsMask(buttonsMask);
        }

        public void SetKeyScanState(string key, bool isDown)
        {
            int scan = PcMemoryMap.MapKeyToScanCode(key);
            if (scan > 0)
            {
                Memory.SetKeyScanCode(scan, isDown);
            }
        }

        public string CreateOriginalBasDownloadUrl()
        {
            if (ActiveCatalogEntry == null) return null;
            byte[] bytes;
            string label;
            if (ActiveCatalogEntry.WasDecodedFromBinary)
            {
                bytes = Encoding.UTF8.GetBytes(ActiveCatalogEntry.SourceCode ?? string.Empty);
                label = "decoded";
            }
            else
            {
                bytes = ActiveCatalogEntry.OriginalSourceBytes;
                if (bytes == null || bytes.Length == 0)
                {
                    string src = ActiveCatalogEntry.SourceCode ?? string.Empty;
                    bytes = Encoding.UTF8.GetBytes(src);
                }
                label = "original";
            }
            string fileName = string.IsNullOrWhiteSpace(ActiveCatalogEntry.FileName) ? "PROGRAM.BAS" : Path.GetFileName(ActiveCatalogEntry.FileName);
            string contentType = ActiveCatalogEntry.WasDecodedFromBinary ? "text/plain; charset=utf-8" : "application/octet-stream";
            string id = _exportStore.Store(fileName, bytes, contentType);
            LogEvent($"Prepared {label} BAS download ({fileName}, {bytes.Length:N0} bytes).");
            return $"/api/export/{id}";
        }

        public string CreateSourceZipDownloadUrl()
        {
            if (!HasSourceZip) return null;
            string fileName = string.IsNullOrWhiteSpace(ActiveCatalogEntry.SourceZipFileName) ? "package.zip" : ActiveCatalogEntry.SourceZipFileName;
            string id = _exportStore.Store(fileName, ActiveCatalogEntry.SourceZipBytes, "application/zip");
            LogEvent($"Prepared original ZIP download ({fileName}, {ActiveCatalogEntry.SourceZipBytes.Length:N0} bytes).");
            return $"/api/export/{id}";
        }

        public string CreateConsoleAppExportUrl()
        {
            if (CurrentProgram == null || CurrentTranspile == null) return null;

            if (HasSourceZip)
            {
                var activeZipBytes = ActiveCatalogEntry.SourceZipBytes;
                var activeZipName = ActiveCatalogEntry.SourceZipFileName;
                var pkgEntries = ProgramCatalog
                    .Where(e =>
                        e.SourceZipBytes is { Length: > 0 } &&
                        (ReferenceEquals(e.SourceZipBytes, activeZipBytes) ||
                         (string.Equals(e.SourceZipFileName, activeZipName, StringComparison.OrdinalIgnoreCase) &&
                          e.SourceZipBytes.Length == activeZipBytes.Length &&
                          e.SourceZipBytes.AsSpan().SequenceEqual(activeZipBytes))))
                    .Select(e =>
                    {
                        var prog = ReferenceEquals(e, ActiveCatalogEntry)
                            ? CurrentProgram
                            : (e.Program ?? QBasicParser.Parse(e.SourceCode ?? string.Empty, e.FileName, new VfsBasSourceResolver(FileSystem)));
                        var tr = ReferenceEquals(e, ActiveCatalogEntry)
                            ? CurrentTranspile
                            : (e.Transpiled ?? QBasicToCSharpTranspiler.Transpile(prog));
                        return new ExportedProgramUnit(prog, tr);
                    })
                    .ToList();

                byte[] pkgZipBytes = ConsoleAppExporter.ExportPackageAsZip(
                    activeZipName,
                    pkgEntries,
                    primaryProgram: null,
                    sourceZipBytes: activeZipBytes,
                    vfs: FileSystem,
                    initialConfig: Config);
                string pkgClassName = QBasicToCSharpTranspiler.SanitizeClassName(activeZipName);
                string pkgFileName = $"{pkgClassName}_Net8App.zip";
                string pkgId = _exportStore.Store(pkgFileName, pkgZipBytes);
                LogEvent($"Generated standalone .NET 8 VS Solution (Console + Desktop CRT App) package ({pkgFileName}, {pkgEntries.Count} program(s), CPU: {Config.ActiveCpu.Name}, {pkgZipBytes.Length:N0} bytes).");
                return $"/api/export/{pkgId}";
            }

            byte[] zipBytes = ConsoleAppExporter.ExportAsZip(CurrentProgram, CurrentTranspile, FileSystem, initialConfig: Config);
            string fileName = $"{CurrentTranspile.ProgramClassName}_Net8App.zip";
            string id = _exportStore.Store(fileName, zipBytes);
            LogEvent($"Generated standalone .NET 8 VS Solution (Console + Desktop CRT App) archive ({fileName}, CPU: {Config.ActiveCpu.Name}, {zipBytes.Length:N0} bytes).");
            return $"/api/export/{id}";
        }

        public MachineTelemetrySnapshot GetTelemetry()
        {
            return Interpreter?.CaptureTelemetry();
        }

        public List<TrackedImageInfo> GetTrackedImages()
        {
            return Interpreter?.CaptureTrackedImages() ?? new List<TrackedImageInfo>();
        }

        #region IQBasicHost

        public string PollKey() => _keyQueue.TryDequeue(out var k) ? k : string.Empty;

        public bool HasPendingKey() => !_keyQueue.IsEmpty;

        public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            TaskCompletionSource<string> tcs;
            lock (_inputLock)
            {
                _currentInputLine.Clear();
                _pendingLineTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                tcs = _pendingLineTcs;
            }
            NotifyChanged();

            using (cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken)))
            {
                return await tcs.Task;
            }
        }

        public async Task PlaySpeakerToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken)
        {
            if (Config.PcSpeakerEnabled && !tone.IsPause && SpeakerToneRequested != null)
            {
                try
                {
                    await SpeakerToneRequested.Invoke(tone);
                }
                catch { }
            }

            int totalMs = tone.DurationMs + tone.GapMs;
            if (totalMs > 0)
            {
                await Task.Delay(totalMs, cancellationToken);
            }
        }

        public void PlayPcm8(byte[] samples, int sampleRate)
        {
            if (samples == null || samples.Length == 0 || !Config.SoundCardEnabled) return;
            _ = PcmRequested?.Invoke(samples, sampleRate);
        }

        public void StopPcm() => _ = PcmStopRequested?.Invoke();

        public void PlayMidi(MidiSequence sequence)
        {
            if (sequence == null || !Config.SoundCardEnabled) return;
            _ = MidiRequested?.Invoke(sequence);
        }

        public void StopMidi() => _ = MidiStopRequested?.Invoke();

        public void LogEvent(string message)
        {
            string category = ClassifyLogCategory(message);
            LogEvent(category, message);
        }

        public void LogEvent(string category, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            lock (Logs)
            {
                Logs.Insert(0, new RuntimeLogEntry
                {
                    Category = string.IsNullOrWhiteSpace(category) ? "SYS" : category,
                    Message = message
                });
                if (Logs.Count > 200) Logs.RemoveAt(Logs.Count - 1);
            }
        }

        public void LogError(string message) => LogEvent("ERR", message);

        private static string ClassifyLogCategory(string message)
        {
            if (string.IsNullOrEmpty(message)) return "SYS";
            if (message.Contains("Runtime error", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("Upload error", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("Export error", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("Download error", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("ERROR", StringComparison.Ordinal) ||
                message.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("invalid directory", StringComparison.OrdinalIgnoreCase))
            {
                return "ERR";
            }
            if (message.Contains("warning", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return "WARN";
            }
            return "SYS";
        }

        #endregion

        public void NotifyChanged() => UiChanged?.Invoke();

        public void Dispose()
        {
            Screen.Changed -= NotifyChanged;
            FileSystem.Changed -= NotifyChanged;
            StopExecution();
        }
    }
}
