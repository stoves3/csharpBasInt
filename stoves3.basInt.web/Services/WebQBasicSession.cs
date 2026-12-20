using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.sourceSample;

namespace stoves3.basInt.web.Services
{
    public record ExportArchiveEntry(string FileName, byte[] ZipBytes, DateTime CreatedUtc);

    public class ExportArchiveStore
    {
        private readonly ConcurrentDictionary<string, ExportArchiveEntry> _items = new();

        public string Store(string fileName, byte[] bytes)
        {
            // Prune entries older than 30 minutes
            var cutoff = DateTime.UtcNow.AddMinutes(-30);
            foreach (var kv in _items)
            {
                if (kv.Value.CreatedUtc < cutoff) _items.TryRemove(kv.Key, out _);
            }

            string id = Guid.NewGuid().ToString("N");
            _items[id] = new ExportArchiveEntry(fileName, bytes, DateTime.UtcNow);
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
    /// VirtualFileSystem, SystemConfig, PC Speaker events, C# Transpiler, and Pausable Interpreter.
    /// </summary>
    public class WebQBasicSession : IQBasicHost, IDisposable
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

        public List<SampleBasProgram> BuiltInSamples { get; }
        public QBasicProgram CurrentProgram { get; private set; }
        public TranspileResult CurrentTranspile { get; private set; }
        public QBasicInterpreter Interpreter { get; private set; }
        public List<RuntimeLogEntry> Logs { get; } = new();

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

        public WebQBasicSession(ExportArchiveStore exportStore)
        {
            _exportStore = exportStore;
            BuiltInSamples = SamplePrograms.GetBuiltInSamples();

            // Preload CRAZYKNT.BAS onto C:\QBASIC and select it by default
            var crazy = BuiltInSamples[0];
            FileSystem.WriteTextFile("C:\\QBASIC\\CRAZYKNT.BAS", crazy.SourceCode, "Program");
            FileSystem.WriteTextFile("C:\\QBASIC\\README.TXT", "CRAZY KNIGHT (1995) — QBasic 1.1 Text Adventure\r\nMounted on C:\\QBASIC\\ by csharpBasInt.\r\n", "Data");

            Screen.Changed += NotifyChanged;
            FileSystem.Changed += NotifyChanged;

            LoadProgram(crazy.FileName, crazy.SourceCode, mountToDrive: false);
        }

        public void LoadProgram(string fileName, string sourceText, bool mountToDrive = true)
        {
            StopExecution();

            string safeName = string.IsNullOrWhiteSpace(fileName) ? "UNTITLED.BAS" : fileName.ToUpperInvariant();
            if (!safeName.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase)) safeName += ".BAS";

            if (mountToDrive)
            {
                string targetPath = $"{FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}\\{safeName}";
                FileSystem.WriteTextFile(targetPath, sourceText, "Program");
            }

            CurrentProgram = QBasicParser.Parse(sourceText, safeName);
            CurrentTranspile = QBasicToCSharpTranspiler.Transpile(CurrentProgram);
            Interpreter = new QBasicInterpreter(CurrentProgram, this, CurrentTranspile.BasToCSharpLineMap);
            Interpreter.StateChanged += NotifyChanged;

            Screen.SetScreenMode(0);
            Screen.SetColor(11, 0);
            Screen.Locate(2, 4);
            Screen.WriteText($"csharpBasInt Virtual PC — {Config.ActiveCpu.Name}", true);
            Screen.SetColor(7, 0);
            Screen.Locate(4, 4);
            Screen.WriteText($"Loaded: {CurrentProgram.Name} ({CurrentProgram.SourceLines.Length} BAS lines -> {CurrentTranspile.CSharpLines.Length} C# lines)", true);
            Screen.Locate(5, 4);
            Screen.WriteText($"Subroutines: {CurrentProgram.Procedures.Count}   Drive: {FileSystem.CurrentDrive}:{FileSystem.CurrentDirectory}", true);
            Screen.SetColor(14, 0);
            Screen.Locate(7, 4);
            Screen.WriteText("Press [Run] to start, or hover tokens in the BAS pane for QBasic help.", true);

            LogEvent($"Loaded & transpiled {safeName} ({CurrentProgram.SourceLines.Length} lines, {CurrentProgram.Procedures.Count} SUBs).");
            NotifyChanged();
        }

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

            StopExecution();
            while (_keyQueue.TryDequeue(out _)) { }
            _runCts = new CancellationTokenSource();
            var ct = _runCts.Token;

            LogEvent($"Running {CurrentProgram.Name} on {Config.ActiveCpu.Name} ({Config.ActiveMonitor.Adapter})...");
            _runTask = Task.Run(async () =>
            {
                await Interpreter.RunAsync(ct);
                NotifyChanged();
            }, ct);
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
                // Start in paused single-step mode
                StopExecution();
                _runCts = new CancellationTokenSource();
                var ct = _runCts.Token;
                Interpreter.Pause();
                _runTask = Task.Run(async () =>
                {
                    await Interpreter.RunAsync(ct);
                    NotifyChanged();
                }, ct);
                NotifyChanged();
                return;
            }

            Interpreter.StepOver();
            NotifyChanged();
        }

        public void StopExecution()
        {
            try
            {
                _runCts?.Cancel();
                lock (_inputLock)
                {
                    _pendingLineTcs?.TrySetCanceled();
                    _pendingLineTcs = null;
                    _currentInputLine.Clear();
                }
                Interpreter?.Resume();
            }
            catch { }
            finally
            {
                _runCts?.Dispose();
                _runCts = null;
            }
            NotifyChanged();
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
                        _currentInputLine.Append(key);
                        Screen.WriteText(key, appendNewLine: false);
                        NotifyChanged();
                    }
                    return;
                }
            }

            // Regular INKEY$ / SLEEP keypress
            string mapped = key == "Enter" ? "\r" : (key == "Space" ? " " : key);
            if (mapped.Length == 1)
            {
                _keyQueue.Enqueue(mapped);
            }
        }

        public void SubmitLineInput(string line)
        {
            lock (_inputLock)
            {
                if (_pendingLineTcs != null)
                {
                    Screen.WriteText(line ?? string.Empty, appendNewLine: true);
                    _currentInputLine.Clear();
                    var tcs = _pendingLineTcs;
                    _pendingLineTcs = null;
                    tcs.TrySetResult(line ?? string.Empty);
                    NotifyChanged();
                    return;
                }
            }

            // If not waiting for INPUT, push each character to INKEY$ queue
            foreach (char ch in line ?? string.Empty)
            {
                _keyQueue.Enqueue(ch.ToString());
            }
        }

        public string CreateConsoleAppExportUrl()
        {
            if (CurrentProgram == null || CurrentTranspile == null) return null;
            byte[] zipBytes = ConsoleAppExporter.ExportAsZip(CurrentProgram, CurrentTranspile, FileSystem);
            string fileName = $"{CurrentTranspile.ProgramClassName}_Net8Console.zip";
            string id = _exportStore.Store(fileName, zipBytes);
            LogEvent($"Generated standalone .NET 8 Console App archive ({fileName}, {zipBytes.Length:N0} bytes).");
            return $"/api/export/{id}";
        }

        public MachineTelemetrySnapshot GetTelemetry()
        {
            return Interpreter?.CaptureTelemetry();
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
                catch
                {
                    // Client disconnected or audio locked before user gesture
                }
            }

            int totalMs = tone.DurationMs + tone.GapMs;
            if (totalMs > 0)
            {
                await Task.Delay(totalMs, cancellationToken);
            }
        }

        public void LogEvent(string message)
        {
            lock (Logs)
            {
                Logs.Insert(0, new RuntimeLogEntry { Message = message });
                if (Logs.Count > 100) Logs.RemoveAt(Logs.Count - 1);
            }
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
