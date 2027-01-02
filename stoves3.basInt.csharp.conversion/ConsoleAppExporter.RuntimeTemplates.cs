namespace stoves3.basInt.csharp.conversion
{
    /// <summary>
    /// Embedded C# source templates bundled into exported standalone .NET 8 Console + Windows Desktop projects:
    /// - StandaloneQBasicHost.cs: full IQBasicHost + IAudioSink + disk-synced VFS + multi-BAS resolver
    /// - NativeWin32CrtWindow.cs: zero-dependency Win32 GDI/User32/WinMM pixel-perfect 4:3 CRT window
    /// - ConsoleRenderer.cs: cross-platform Console text renderer + 24-bit ANSI half-block graphics fallback
    /// </summary>
    internal static class ConsoleAppRuntimeTemplates
    {
        public static string GenerateStandaloneHost() =>
@"using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;

namespace GeneratedQBasicApp
{
    /// <summary>
    /// Full-fidelity standalone host connecting RetroQB's QBasic Virtual PC engine
    /// to either the native Console, a zero-dependency Windows Win32 CRT graphics window,
    /// or cross-platform 24-bit ANSI terminal graphics.
    /// </summary>
    internal sealed class StandaloneQBasicHost : IQBasicHost, IAudioSink, IDisposable
    {
        public VirtualScreenBuffer Screen { get; } = new VirtualScreenBuffer(80, 25);
        public VirtualFileSystem FileSystem { get; } = new VirtualFileSystem();
        public SystemConfig Config { get; } = new SystemConfig();
        public PcSpeakerState Speaker { get; } = new PcSpeakerState();
        public PcMemoryMap Memory { get; private set; } = new PcMemoryMap();
        public IAudioSink AudioSink => this;
        public VirtualMouseState Mouse { get; } = new VirtualMouseState();

        private readonly ConcurrentQueue<string> _keyQueue = new();
        private readonly object _inputLock = new();
        private TaskCompletionSource<string> _pendingLineTcs;
        private readonly StringBuilder _currentInputLine = new();
        private volatile int _shiftFlags;
        private readonly bool _forceWindow;
        private readonly bool _forceAnsi;
        private readonly bool _initialScanlines;
        private readonly string _drivesRoot;
        private readonly string _appTitle;
        private CancellationTokenSource _sessionCts;
        private readonly ConsoleRenderer _consoleRenderer;
        private NativeWin32CrtWindow _crtWindow;
        private readonly object _windowLock = new();
        private volatile bool _inLauncherMode;
        private bool _disposed;

        // Track last normalized pointer coordinates for clickable CRT launcher menus
        private double _lastMouseNormX = -1;
        private double _lastMouseNormY = -1;
        private int _lastMouseButtons;

        // Windows audio handles (PC Speaker waveOut, Sound Blaster PCM & General MIDI via winmm.dll)
        private readonly object _audioLock = new();
        private bool _timerPeriodActive;
        private IntPtr _spkHandle = IntPtr.Zero;
        private double _spkPhase;
        private double _spkLpState;
        private readonly List<SpeakerBuffer> _spkBuffers = new();
        private GCHandle _pcmPin;
        private bool _pcmPinned;
        private IntPtr _midiHandle = IntPtr.Zero;
        private CancellationTokenSource _midiCts;

        private sealed class SpeakerBuffer
        {
            public GCHandle DataPin;
            public GCHandle HeaderPin;
            public uint HeaderSize;
            public IntPtr HeaderPtr;
        }

        public int KeyboardShiftStatus => _shiftFlags;
        public bool IsWindowActive => _crtWindow != null && !_crtWindow.IsClosed;
        public bool IsWindowClosed => _crtWindow != null && _crtWindow.IsClosed;
        public bool IsWaitingForLineInput { get { lock (_inputLock) return _pendingLineTcs != null; } }
        public string ActiveProgramName { get; private set; }

        public StandaloneQBasicHost(
            string appTitle,
            string initialDosDir,
            bool forceWindow,
            bool forceAnsi,
            bool scanlines,
            CpuProfileId cpuProfile,
            CancellationTokenSource sessionCts)
        {
            _appTitle = string.IsNullOrWhiteSpace(appTitle) ? ""RetroQB App"" : appTitle;
            _forceWindow = forceWindow;
            _forceAnsi = forceAnsi;
            _initialScanlines = scanlines;
            _sessionCts = sessionCts;

            if (OperatingSystem.IsWindows())
            {
                try { _timerPeriodActive = timeBeginPeriod(1) == 0; } catch { }
            }

            Config.CpuProfileId = cpuProfile;
            Config.PcSpeakerEnabled = true;

            Memory.Audio.Sink = this;

            _drivesRoot = LocateDrivesDirectory();
            LoadDrivesFromDisk();
            EnsureEmbeddedSourcesInVfs();
            SetInitialDosDirectory(initialDosDir);

            _consoleRenderer = new ConsoleRenderer(Screen, Config);
            Screen.Changed += OnScreenChanged;

            if (_forceWindow && OperatingSystem.IsWindows())
            {
                EnsureWin32Window();
            }
        }

        public void ReplaceSessionCancellationSource(CancellationTokenSource newCts)
        {
            _sessionCts = newCts;
        }

        public void ResetForNextProgram(string initialDosDir)
        {
            StopMidi();
            StopPcm();
            StopSpeaker();
            SyncFilesToDisk();
            ClearQueuedInput();
            _inLauncherMode = false;

            Memory = new PcMemoryMap();
            Memory.Audio.Sink = this;
            Mouse.Reset(80 * 9, 25 * 16);
            Screen.SetScreenMode(0, 0, 0, 0, forceReset: true);
            Screen.ResetDefaultPalette();
            Screen.ResetGraphicsViewport();
            Screen.ResetLogicalWindow();
            Screen.SetColor(7, 0);
            Screen.Cls(0);
            Screen.Locate(1, 1, cursorVisible: false);
            SetInitialDosDirectory(initialDosDir);
            _crtWindow?.NotifyFrameDirty();
        }

        public void ClearQueuedInput()
        {
            while (_keyQueue.TryDequeue(out _)) { }
            lock (_inputLock)
            {
                _pendingLineTcs?.TrySetCanceled();
                _pendingLineTcs = null;
                _currentInputLine.Clear();
            }
        }

        public void SetActiveProgramName(string programName)
        {
            ActiveProgramName = programName;
            string title = $""{programName} — {_appTitle}"";
            try { if (!_forceWindow && !Console.IsOutputRedirected) Console.Title = title; } catch { }
            _crtWindow?.SetTitle(title);
        }

        private void OnScreenChanged()
        {
            if (_disposed) return;

            if (Screen.IsGraphicsMode && !_forceAnsi && OperatingSystem.IsWindows())
            {
                EnsureWin32Window();
            }

            if (_crtWindow != null)
            {
                _crtWindow.NotifyFrameDirty();
            }
            else if (!_inLauncherMode)
            {
                _consoleRenderer.RenderIfNeeded(allowAnsiGraphics: _forceAnsi || !OperatingSystem.IsWindows());
            }
        }

        private void EnsureWin32Window()
        {
            if (_crtWindow != null || !OperatingSystem.IsWindows()) return;
            lock (_windowLock)
            {
                if (_crtWindow != null || _disposed) return;
                string title = string.IsNullOrEmpty(ActiveProgramName) ? _appTitle : $""{ActiveProgramName} — {_appTitle}"";
                _crtWindow = new NativeWin32CrtWindow(this, title, _initialScanlines, () =>
                {
                    try { _sessionCts?.Cancel(); } catch { }
                    lock (_inputLock)
                    {
                        _pendingLineTcs?.TrySetCanceled();
                        _pendingLineTcs = null;
                    }
                });
                _crtWindow.Start();
            }
        }

        public void WaitForWindowClosePrompt(string statusText, bool returnToLauncher = false)
        {
            if (_crtWindow == null || _crtWindow.IsClosed) return;
            string hint = returnToLauncher ? ""Press any key or click to return to launcher"" : ""Press any key or close window"";
            _crtWindow.SetTitle($""{ActiveProgramName ?? _appTitle} — {statusText} ({hint})"");
            _crtWindow.NotifyFrameDirty();

            // Drain any stale key press held down at program exit
            while (_keyQueue.TryDequeue(out _)) { }
            int prevButtons = _lastMouseButtons;
            while (_crtWindow != null && !_crtWindow.IsClosed)
            {
                if (_keyQueue.TryDequeue(out _)) break;
                int curButtons = _lastMouseButtons;
                if (returnToLauncher && (curButtons & 1) != 0 && (prevButtons & 1) == 0) break;
                prevButtons = curButtons;
                Thread.Sleep(30);
            }
            while (_keyQueue.TryDequeue(out _)) { }
        }

        /// <summary>
        /// Renders a retro QBasic-styled program launcher directly inside the native Win32 CRT window
        /// (used for the Windows Desktop WinExe build and --window mode when multiple .BAS files are bundled).
        /// Returns the selected .BAS filename, or null when the user chooses Exit or closes the window.
        /// </summary>
        public string ShowCrtLauncherMenu(string packageTitle, string[] basFiles, string defaultBasFile, string statusMessage)
        {
            if (basFiles == null || basFiles.Length == 0) return null;
            if (!OperatingSystem.IsWindows()) return null;

            _inLauncherMode = true;
            StopMidi();
            StopPcm();
            StopSpeaker();
            ClearQueuedInput();
            EnsureWin32Window();
            if (_crtWindow == null || _crtWindow.IsClosed) { _inLauncherMode = false; return null; }

            _crtWindow.SetTitle($""{packageTitle} — Program Launcher"");

            Memory = new PcMemoryMap();
            Memory.Audio.Sink = this;
            Screen.SetScreenMode(0, 0, 0, 0, forceReset: true);
            Screen.ResetDefaultPalette();
            Screen.ResetGraphicsViewport();
            Screen.ResetLogicalWindow();
            Mouse.Reset(80 * 9, 25 * 16);

            int totalItems = basFiles.Length + 1; // 0..N-1 = programs, N = Exit
            int selected = 0;
            const int maxVisible = 12;
            int scrollOffset = 0;
            int prevButtons = _lastMouseButtons;

            void DrawBox(int top, int left, int width, int height, int fg, int bg)
            {
                Screen.SetColor(fg, bg);
                Screen.Locate(top, left, false);
                Screen.WriteText(""\u2554"" + new string('\u2550', width - 2) + ""\u2557"");
                for (int r = 1; r < height - 1; r++)
                {
                    Screen.Locate(top + r, left, false);
                    Screen.WriteText(""\u2551"" + new string(' ', width - 2) + ""\u2551"");
                }
                Screen.Locate(top + height - 1, left, false);
                Screen.WriteText(""\u255A"" + new string('\u2550', width - 2) + ""\u255D"");
            }

            void DrawMenu()
            {
                if (selected < scrollOffset) scrollOffset = selected;
                if (selected >= scrollOffset + maxVisible) scrollOffset = selected - maxVisible + 1;
                if (scrollOffset < 0) scrollOffset = 0;

                Screen.SetColor(15, 1);
                Screen.Cls(0);

                // Top header bar
                Screen.SetColor(0, 7);
                Screen.Locate(1, 1, false);
                string hdr = $"" {packageTitle} — RetroQB Multi-Program Launcher"";
                Screen.WriteText(hdr.Length >= 80 ? hdr[..80] : hdr.PadRight(80));

                DrawBox(3, 6, 70, 19, 15, 1);

                Screen.SetColor(14, 1);
                Screen.Locate(4, 9, false);
                string prompt = ""Select a .BAS program to launch:"";
                Screen.WriteText(prompt);

                if (!string.IsNullOrWhiteSpace(statusMessage))
                {
                    Screen.SetColor(11, 1);
                    Screen.Locate(5, 9, false);
                    string msg = statusMessage.Length > 64 ? statusMessage[..64] : statusMessage;
                    Screen.WriteText(msg.PadRight(64));
                }

                int listStartRow = 7;
                for (int vis = 0; vis < maxVisible; vis++)
                {
                    int idx = scrollOffset + vis;
                    int row = listStartRow + vis;
                    Screen.Locate(row, 8, false);

                    if (idx >= totalItems)
                    {
                        Screen.SetColor(15, 1);
                        Screen.WriteText(new string(' ', 66));
                        continue;
                    }

                    bool isSel = idx == selected;
                    string label;
                    if (idx < basFiles.Length)
                    {
                        string fn = basFiles[idx];
                        bool isDefault = fn.Equals(defaultBasFile, StringComparison.OrdinalIgnoreCase);
                        bool isSetup = Path.GetFileNameWithoutExtension(fn).Equals(""SETUP"", StringComparison.OrdinalIgnoreCase);
                        string tag = isSetup ? ""  (setup)"" : (isDefault ? ""  (default)"" : string.Empty);
                        label = $""  {idx + 1,2}. {fn}{tag}"";
                    }
                    else
                    {
                        label = ""   0. Exit"";
                    }

                    if (label.Length > 64) label = label[..64];
                    if (isSel)
                    {
                        Screen.SetColor(0, 3);
                        Screen.WriteText(""\u25BA"" + label.PadRight(65));
                    }
                    else
                    {
                        Screen.SetColor(idx == basFiles.Length ? 12 : 15, 1);
                        Screen.WriteText("" "" + label.PadRight(65));
                    }
                }

                if (totalItems > maxVisible)
                {
                    Screen.SetColor(11, 1);
                    Screen.Locate(20, 9, false);
                    Screen.WriteText($""Showing {scrollOffset + 1}-{Math.Min(totalItems, scrollOffset + maxVisible)} of {totalItems}  (\u2191/\u2193 to scroll)"");
                }

                // Bottom hint bar
                Screen.SetColor(0, 7);
                Screen.Locate(25, 1, false);
                string footer = "" \u2191/\u2193 Select   Enter Launch   1-9 Quick Pick   Click Item   Esc/0 Exit"";
                Screen.WriteText(footer.Length >= 80 ? footer[..80] : footer.PadRight(80));

                _crtWindow?.NotifyFrameDirty();
            }

            DrawMenu();

            try
            {
                while (_crtWindow != null && !_crtWindow.IsClosed)
                {
                    // Mouse hover & click support inside the 80x25 menu box
                    double nx = _lastMouseNormX;
                    double ny = _lastMouseNormY;
                    int buttons = _lastMouseButtons;
                    bool clicked = (buttons & 1) != 0 && (prevButtons & 1) == 0;
                    prevButtons = buttons;

                    if (nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1)
                    {
                        int mRow = 1 + (int)Math.Floor(ny * 25.0);
                        int mCol = 1 + (int)Math.Floor(nx * 80.0);
                        if (mCol >= 8 && mCol <= 73 && mRow >= 7 && mRow < 7 + maxVisible)
                        {
                            int hitIdx = scrollOffset + (mRow - 7);
                            if (hitIdx >= 0 && hitIdx < totalItems)
                            {
                                if (hitIdx != selected)
                                {
                                    selected = hitIdx;
                                    DrawMenu();
                                }
                                if (clicked)
                                {
                                    return selected < basFiles.Length ? basFiles[selected] : null;
                                }
                            }
                        }
                    }

                    string key = PollKey();
                    if (!string.IsNullOrEmpty(key))
                    {
                        if (key == ""\0H"") // Up
                        {
                            selected = (selected - 1 + totalItems) % totalItems;
                            DrawMenu();
                        }
                        else if (key == ""\0P"") // Down
                        {
                            selected = (selected + 1) % totalItems;
                            DrawMenu();
                        }
                        else if (key == ""\0G"") // Home
                        {
                            selected = 0;
                            DrawMenu();
                        }
                        else if (key == ""\0O"") // End
                        {
                            selected = totalItems - 1;
                            DrawMenu();
                        }
                        else if (key == ""\r"" || key == ""\n"" || key == "" "")
                        {
                            return selected < basFiles.Length ? basFiles[selected] : null;
                        }
                        else if (key == ""\x1B"" || key == ""0"" || key.Equals(""q"", StringComparison.OrdinalIgnoreCase) || key.Equals(""x"", StringComparison.OrdinalIgnoreCase))
                        {
                            return null;
                        }
                        else if (key.Length == 1 && key[0] >= '1' && key[0] <= '9')
                        {
                            int pick = key[0] - '1';
                            if (pick < basFiles.Length)
                            {
                                selected = pick;
                                DrawMenu();
                                return basFiles[pick];
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(25);
                    }
                }
                return null;
            }
            finally
            {
                _inLauncherMode = false;
                ClearQueuedInput();
            }
        }

        public void FlushRedirectedOutputIfNeeded()
        {
            if (_crtWindow != null) return;
            if (Console.IsOutputRedirected)
            {
                if (Screen.IsGraphicsMode && _forceAnsi)
                {
                    _consoleRenderer.RenderAnsiGraphicsFrameToStdout();
                }
                else
                {
                    string text = Screen.SnapshotPlainText();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        Console.WriteLine(text.TrimEnd());
                    }
                }
            }
            else
            {
                _consoleRenderer.RenderIfNeeded(allowAnsiGraphics: _forceAnsi || !OperatingSystem.IsWindows(), force: true);
            }
        }

        #region Keyboard & Mouse Input

        public void UpdateKeyModifiers(bool shift, bool ctrl, bool alt)
        {
            int flags = 0;
            if (shift) flags |= 3;
            if (ctrl) flags |= 4;
            if (alt) flags |= 8;
            _shiftFlags = flags;
        }

        public void SetRawScanCode(int scanCode, bool isDown)
        {
            if (scanCode > 0 && scanCode < 128)
            {
                Memory.SetKeyScanCode(scanCode, isDown);
            }
        }

        public void UpdateMouse(double normX, double normY, int buttonsMask)
        {
            _lastMouseNormX = normX;
            _lastMouseNormY = normY;
            _lastMouseButtons = buttonsMask;
            Mouse.SetFromNormalized(normX, normY, Screen.PixelWidth, Screen.PixelHeight);
            Mouse.SetButtonsMask(buttonsMask);
        }

        public void SendKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return;

            lock (_inputLock)
            {
                if (_pendingLineTcs != null)
                {
                    if (key == ""\r"" || key == ""\n"" || key == ""Enter"")
                    {
                        string submitted = _currentInputLine.ToString();
                        _currentInputLine.Clear();
                        Screen.WriteText(string.Empty, appendNewLine: true);
                        var tcs = _pendingLineTcs;
                        _pendingLineTcs = null;
                        tcs.TrySetResult(submitted);
                        return;
                    }
                    if (key == ""\b"" || key == ""Backspace"")
                    {
                        if (_currentInputLine.Length > 0)
                        {
                            _currentInputLine.Length--;
                            Screen.WriteText(""\b"", appendNewLine: false);
                        }
                        return;
                    }
                    if (key.Length == 1 && !char.IsControl(key[0]))
                    {
                        _currentInputLine.Append(key);
                        Screen.WriteText(key, appendNewLine: false);
                    }
                    return;
                }
            }

            if (key.Length == 1 || (key.Length == 2 && key[0] == '\0'))
            {
                _keyQueue.Enqueue(key);
            }
        }

        public void SendCharCode(int code)
        {
            int normalized = ((code % 256) + 256) % 256;
            if (normalized is 13 or 10) { SendKey(""\r""); return; }
            if (normalized == 8) { SendKey(""\b""); return; }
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
                    }
                    return;
                }
            }

            _keyQueue.Enqueue(mapped);
        }

        public string PollKey()
        {
            if (_keyQueue.TryDequeue(out var q)) return q;
            if (_crtWindow != null) return string.Empty;

            try
            {
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var key = Console.ReadKey(intercept: true);
                    UpdateKeyModifiers(
                        (key.Modifiers & ConsoleModifiers.Shift) != 0,
                        (key.Modifiers & ConsoleModifiers.Control) != 0,
                        (key.Modifiers & ConsoleModifiers.Alt) != 0);
                    return MapConsoleKey(key);
                }
            }
            catch { }
            return string.Empty;
        }

        public bool HasPendingKey()
        {
            if (!_keyQueue.IsEmpty) return true;
            if (_crtWindow != null) return false;
            try { return !Console.IsInputRedirected && Console.KeyAvailable; }
            catch { return false; }
        }

        public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            if (_crtWindow != null)
            {
                TaskCompletionSource<string> tcs;
                lock (_inputLock)
                {
                    _currentInputLine.Clear();
                    tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pendingLineTcs = tcs;
                }
                _crtWindow.NotifyFrameDirty();
                using var reg = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
                return await tcs.Task.ConfigureAwait(false);
            }

            return await Task.Run(() =>
            {
                string line = Console.ReadLine() ?? string.Empty;
                Screen.WriteText(line, appendNewLine: true);
                return line;
            }, cancellationToken).ConfigureAwait(false);
        }

        private static string MapConsoleKey(ConsoleKeyInfo key)
        {
            bool alt = (key.Modifiers & ConsoleModifiers.Alt) != 0;
            if (alt && key.Key >= ConsoleKey.A && key.Key <= ConsoleKey.Z)
            {
                int altScan = key.Key switch
                {
                    ConsoleKey.Q => 16, ConsoleKey.W => 17, ConsoleKey.E => 18, ConsoleKey.R => 19, ConsoleKey.T => 20,
                    ConsoleKey.Y => 21, ConsoleKey.U => 22, ConsoleKey.I => 23, ConsoleKey.O => 24, ConsoleKey.P => 25,
                    ConsoleKey.A => 30, ConsoleKey.S => 31, ConsoleKey.D => 32, ConsoleKey.F => 33, ConsoleKey.G => 34,
                    ConsoleKey.H => 35, ConsoleKey.J => 36, ConsoleKey.K => 37, ConsoleKey.L => 38,
                    ConsoleKey.Z => 44, ConsoleKey.X => 45, ConsoleKey.C => 46, ConsoleKey.V => 47, ConsoleKey.B => 48,
                    ConsoleKey.N => 49, ConsoleKey.M => 50,
                    _ => 0
                };
                if (altScan > 0) return ""\0"" + (char)altScan;
            }

            return key.Key switch
            {
                ConsoleKey.Enter => ""\r"",
                ConsoleKey.Escape => ""\x1B"",
                ConsoleKey.Backspace => ""\b"",
                ConsoleKey.Tab => ""\t"",
                ConsoleKey.UpArrow => ""\0H"",
                ConsoleKey.DownArrow => ""\0P"",
                ConsoleKey.LeftArrow => ""\0K"",
                ConsoleKey.RightArrow => ""\0M"",
                ConsoleKey.Home => ""\0G"",
                ConsoleKey.End => ""\0O"",
                ConsoleKey.PageUp => ""\0I"",
                ConsoleKey.PageDown => ""\0Q"",
                ConsoleKey.Delete => ""\0S"",
                ConsoleKey.Insert => ""\0R"",
                ConsoleKey.F1 => ""\0;"",
                ConsoleKey.F2 => ""\0<"",
                ConsoleKey.F3 => ""\0="",
                ConsoleKey.F4 => ""\0>"",
                ConsoleKey.F5 => ""\0?"",
                ConsoleKey.F6 => ""\0@"",
                ConsoleKey.F7 => ""\0A"",
                ConsoleKey.F8 => ""\0B"",
                ConsoleKey.F9 => ""\0C"",
                ConsoleKey.F10 => ""\0D"",
                _ => key.KeyChar != '\0' ? key.KeyChar.ToString() : string.Empty
            };
        }

        #endregion

        #region Audio (PC Speaker, Sound Blaster 8-bit PCM, SBMIDI)

        private const int SpeakerSampleRate = 44100;

        public async Task PlaySpeakerToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken)
        {
            if (tone == null) return;
            int durMs = Math.Max(0, tone.DurationMs);
            int gapMs = Math.Max(0, tone.GapMs);
            int totalMs = durMs + gapMs;
            if (totalMs <= 0) return;

            var sw = System.Diagnostics.Stopwatch.StartNew();

            if (!tone.IsPause && durMs > 0 && Config.PcSpeakerEnabled && Config.PcSpeakerVolume > 0.001 && OperatingSystem.IsWindows())
            {
                double freq = Math.Clamp(tone.FrequencyHz, 20.0, 20000.0);
                double vol = Math.Clamp(Config.PcSpeakerVolume, 0.0, 0.6);
                int inlineGapMs = Math.Min(gapMs, 200);
                short[] pcm = SynthesizePcSpeakerPcm(freq, durMs, inlineGapMs, vol);
                QueueSpeakerPcm(pcm);
                int remaining = totalMs - (int)sw.ElapsedMilliseconds;
                if (remaining > 0)
                {
                    try { await Task.Delay(remaining, cancellationToken).ConfigureAwait(false); }
                    catch (OperationCanceledException) { StopSpeaker(); return; }
                }
                return;
            }

            try
            {
                await Task.Delay(totalMs, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }

        private short[] SynthesizePcSpeakerPcm(double freqHz, int durMs, int gapMs, double volume)
        {
            int toneSamples = Math.Max(1, (int)Math.Round(SpeakerSampleRate * (durMs / 1000.0)));
            int gapSamples = Math.Max(0, (int)Math.Round(SpeakerSampleRate * (gapMs / 1000.0)));
            short[] pcm = new short[toneSamples + gapSamples];

            double amp = Math.Clamp(volume * 0.85, 0.01, 0.5) * 32000.0;
            double phaseStep = freqHz / SpeakerSampleRate;
            int rampSamples = Math.Min(toneSamples / 4, (int)(SpeakerSampleRate * 0.0018)); // ~1.8ms anti-click envelope
            if (rampSamples < 1 && toneSamples >= 4) rampSamples = 1;

            // Gentle 1-pole RC low-pass (~3.8 kHz) approximating a physical IBM PC speaker cone
            const double lpAlpha = 0.40;
            double phase = _spkPhase;
            double lp = _spkLpState;

            for (int i = 0; i < toneSamples; i++)
            {
                double raw = phase < 0.5 ? 1.0 : -1.0;
                lp += lpAlpha * (raw - lp);

                double env = 1.0;
                if (rampSamples > 0)
                {
                    if (i < rampSamples) env = (double)i / rampSamples;
                    else if (i >= toneSamples - rampSamples) env = (double)(toneSamples - 1 - i) / rampSamples;
                }

                double sample = lp * amp * env;
                if (sample > 32767.0) sample = 32767.0;
                else if (sample < -32768.0) sample = -32768.0;
                pcm[i] = (short)sample;

                phase += phaseStep;
                if (phase >= 1.0) phase -= Math.Floor(phase);
            }

            // Softly settle filter state into gap silence so consecutive PLAY notes remain click-free
            for (int i = toneSamples; i < pcm.Length; i++)
            {
                lp *= 0.6;
                pcm[i] = (short)(lp * amp * 0.25);
            }

            _spkPhase = gapSamples > 0 ? 0.0 : phase;
            _spkLpState = gapSamples > 0 ? 0.0 : lp;
            return pcm;
        }

        private void QueueSpeakerPcm(short[] pcm)
        {
            if (pcm == null || pcm.Length == 0 || !OperatingSystem.IsWindows()) return;
            lock (_audioLock)
            {
                if (!EnsureSpeakerOpenLocked()) return;
                ReclaimCompletedSpeakerBuffersLocked(waitAll: false);

                byte[] bytes = new byte[pcm.Length * 2];
                System.Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);

                var dataPin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                var hdr = new WAVEHDR
                {
                    lpData = dataPin.AddrOfPinnedObject(),
                    dwBufferLength = (uint)bytes.Length,
                    dwFlags = 0
                };
                uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
                var hdrPin = GCHandle.Alloc(hdr, GCHandleType.Pinned);
                IntPtr hdrPtr = hdrPin.AddrOfPinnedObject();

                if (waveOutPrepareHeader(_spkHandle, hdrPtr, hdrSize) != 0)
                {
                    hdrPin.Free();
                    dataPin.Free();
                    return;
                }
                if (waveOutWrite(_spkHandle, hdrPtr, hdrSize) != 0)
                {
                    try { waveOutUnprepareHeader(_spkHandle, hdrPtr, hdrSize); } catch { }
                    hdrPin.Free();
                    dataPin.Free();
                    return;
                }

                _spkBuffers.Add(new SpeakerBuffer
                {
                    DataPin = dataPin,
                    HeaderPin = hdrPin,
                    HeaderSize = hdrSize,
                    HeaderPtr = hdrPtr
                });
            }
        }

        private bool EnsureSpeakerOpenLocked()
        {
            if (_spkHandle != IntPtr.Zero) return true;
            var fmt = new WAVEFORMATEX
            {
                wFormatTag = WAVE_FORMAT_PCM,
                nChannels = 1,
                nSamplesPerSec = SpeakerSampleRate,
                nAvgBytesPerSec = SpeakerSampleRate * 2,
                nBlockAlign = 2,
                wBitsPerSample = 16,
                cbSize = 0
            };
            if (waveOutOpen(out IntPtr hOut, WAVE_MAPPER, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0 || hOut == IntPtr.Zero)
                return false;
            _spkHandle = hOut;
            return true;
        }

        private void ReclaimCompletedSpeakerBuffersLocked(bool waitAll)
        {
            for (int i = _spkBuffers.Count - 1; i >= 0; i--)
            {
                var b = _spkBuffers[i];
                var hdr = Marshal.PtrToStructure<WAVEHDR>(b.HeaderPtr);
                if (waitAll || (hdr.dwFlags & WHDR_DONE) != 0)
                {
                    try { waveOutUnprepareHeader(_spkHandle, b.HeaderPtr, b.HeaderSize); } catch { }
                    if (b.HeaderPin.IsAllocated) b.HeaderPin.Free();
                    if (b.DataPin.IsAllocated) b.DataPin.Free();
                    _spkBuffers.RemoveAt(i);
                }
            }
        }

        public void StopSpeaker()
        {
            if (!OperatingSystem.IsWindows()) return;
            lock (_audioLock)
            {
                if (_spkHandle != IntPtr.Zero)
                {
                    try { waveOutReset(_spkHandle); } catch { }
                    ReclaimCompletedSpeakerBuffersLocked(waitAll: true);
                    try { waveOutClose(_spkHandle); } catch { }
                    _spkHandle = IntPtr.Zero;
                }
                _spkPhase = 0.0;
                _spkLpState = 0.0;
            }
        }

        public void PlayPcm8(byte[] samples, int sampleRate)
        {
            if (!OperatingSystem.IsWindows() || samples == null || samples.Length == 0) return;
            int rate = Math.Clamp(sampleRate, 4000, 48000);
            byte[] wav = BuildPcm8Wav(samples, rate);
            lock (_audioLock)
            {
                try { PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
                ReleasePcmPinLocked();
                _pcmPin = GCHandle.Alloc(wav, GCHandleType.Pinned);
                _pcmPinned = true;
                try { PlaySoundW(_pcmPin.AddrOfPinnedObject(), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT); }
                catch { ReleasePcmPinLocked(); }
            }
        }

        public void StopPcm()
        {
            if (!OperatingSystem.IsWindows()) return;
            lock (_audioLock)
            {
                try { PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
                ReleasePcmPinLocked();
            }
        }

        public void PlayMidi(MidiSequence sequence)
        {
            if (!OperatingSystem.IsWindows() || sequence == null || sequence.Events.Count == 0) return;
            StopMidi();
            var cts = new CancellationTokenSource();
            lock (_audioLock) { _midiCts = cts; }

            Task.Run(async () =>
            {
                IntPtr hMidi = IntPtr.Zero;
                try
                {
                    if (midiOutOpen(out hMidi, MIDI_MAPPER, IntPtr.Zero, IntPtr.Zero, 0) != 0 || hMidi == IntPtr.Zero)
                        return;
                    lock (_audioLock) { _midiHandle = hMidi; }

                    var events = sequence.Events;
                    while (!cts.IsCancellationRequested)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < events.Count && !cts.IsCancellationRequested; i++)
                        {
                            var ev = events[i];
                            double waitMs = ev.TimeMs - sw.Elapsed.TotalMilliseconds;
                            if (waitMs > 2)
                                await Task.Delay((int)Math.Min(waitMs, 5000), cts.Token).ConfigureAwait(false);
                            uint msg = (uint)(ev.Status | (ev.Data1 << 8) | (ev.Data2 << 16));
                            midiOutShortMsg(hMidi, msg);
                        }
                        double tail = sequence.DurationMs - sw.Elapsed.TotalMilliseconds;
                        if (tail > 5 && !cts.IsCancellationRequested)
                            await Task.Delay((int)Math.Min(tail, 5000), cts.Token).ConfigureAwait(false);
                        midiOutReset(hMidi);
                    }
                }
                catch { }
                finally
                {
                    if (hMidi != IntPtr.Zero)
                    {
                        try { midiOutReset(hMidi); midiOutClose(hMidi); } catch { }
                        lock (_audioLock) { if (_midiHandle == hMidi) _midiHandle = IntPtr.Zero; }
                    }
                }
            });
        }

        public void StopMidi()
        {
            if (!OperatingSystem.IsWindows()) return;
            lock (_audioLock)
            {
                try { _midiCts?.Cancel(); _midiCts?.Dispose(); } catch { }
                _midiCts = null;
                if (_midiHandle != IntPtr.Zero)
                {
                    try { midiOutReset(_midiHandle); } catch { }
                }
            }
        }

        private void ReleasePcmPinLocked()
        {
            if (_pcmPinned)
            {
                _pcmPin.Free();
                _pcmPinned = false;
            }
        }

        private static byte[] BuildPcm8Wav(byte[] pcm, int sampleRate)
        {
            byte[] wav = new byte[44 + pcm.Length];
            Encoding.ASCII.GetBytes(""RIFF"").CopyTo(wav, 0);
            BitConverter.GetBytes(36 + pcm.Length).CopyTo(wav, 4);
            Encoding.ASCII.GetBytes(""WAVEfmt "").CopyTo(wav, 8);
            BitConverter.GetBytes(16).CopyTo(wav, 16);
            BitConverter.GetBytes((short)1).CopyTo(wav, 20);
            BitConverter.GetBytes((short)1).CopyTo(wav, 22);
            BitConverter.GetBytes(sampleRate).CopyTo(wav, 24);
            BitConverter.GetBytes(sampleRate).CopyTo(wav, 28);
            BitConverter.GetBytes((short)1).CopyTo(wav, 32);
            BitConverter.GetBytes((short)8).CopyTo(wav, 34);
            Encoding.ASCII.GetBytes(""data"").CopyTo(wav, 36);
            BitConverter.GetBytes(pcm.Length).CopyTo(wav, 40);
            System.Buffer.BlockCopy(pcm, 0, wav, 44, pcm.Length);
            return wav;
        }

        private const uint SND_ASYNC = 0x0001;
        private const uint SND_NODEFAULT = 0x0002;
        private const uint SND_MEMORY = 0x0004;
        private const uint MIDI_MAPPER = 0xFFFFFFFF;
        private const uint WAVE_MAPPER = 0xFFFFFFFF;
        private const ushort WAVE_FORMAT_PCM = 1;
        private const uint WHDR_DONE = 0x00000001;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport(""winmm.dll"")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport(""winmm.dll"")]
        private static extern uint timeEndPeriod(uint uPeriod);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutOpen(out IntPtr phwo, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutReset(IntPtr hwo);

        [DllImport(""winmm.dll"")]
        private static extern uint waveOutClose(IntPtr hwo);

        [DllImport(""winmm.dll"", CharSet = CharSet.Unicode)]
        private static extern bool PlaySoundW(IntPtr pszSound, IntPtr hmod, uint fdwSound);

        [DllImport(""winmm.dll"")]
        private static extern uint midiOutOpen(out IntPtr lphmo, uint uDeviceID, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

        [DllImport(""winmm.dll"")]
        private static extern uint midiOutShortMsg(IntPtr hmo, uint dwMsg);

        [DllImport(""winmm.dll"")]
        private static extern uint midiOutReset(IntPtr hmo);

        [DllImport(""winmm.dll"")]
        private static extern uint midiOutClose(IntPtr hmo);

        #endregion

        #region Virtual File System & Multi-BAS Program Resolution

        public bool TryResolveBasProgram(string programName, out string resolvedName, out string sourceText)
        {
            resolvedName = null;
            sourceText = null;
            if (string.IsNullOrWhiteSpace(programName)) return false;

            string raw = programName.Trim();
            string bare = Path.GetFileName(raw.Replace('\\', '/'));
            string withExt = bare.EndsWith("".BAS"", StringComparison.OrdinalIgnoreCase) ? bare : bare + "".BAS"";

            if (FileSystem.TryGetFile(raw, out var entry) ||
                FileSystem.TryGetFile(raw.EndsWith("".BAS"", StringComparison.OrdinalIgnoreCase) ? raw : raw + "".BAS"", out entry) ||
                FileSystem.TryGetFile(withExt, out entry) ||
                FileSystem.TryGetFile(bare, out entry))
            {
                resolvedName = entry.FileName;
                sourceText = BinaryBasDecoder.DecodeBas(entry.Content ?? Array.Empty<byte>()).Text;
                return true;
            }

            // Search any subdirectory in VFS by filename
            foreach (var f in FileSystem.GetAllFiles())
            {
                if (f.FileName.Equals(withExt, StringComparison.OrdinalIgnoreCase) ||
                    f.FileName.Equals(bare, StringComparison.OrdinalIgnoreCase))
                {
                    resolvedName = f.FileName;
                    sourceText = BinaryBasDecoder.DecodeBas(f.Content ?? Array.Empty<byte>()).Text;
                    return true;
                }
            }

            // Fallback: check embedded source/ resources in this assembly
            var asm = Assembly.GetExecutingAssembly();
            foreach (var resName in asm.GetManifestResourceNames())
            {
                if (resName.EndsWith(""."" + withExt, StringComparison.OrdinalIgnoreCase) ||
                    resName.EndsWith(""."" + bare, StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = asm.GetManifestResourceStream(resName);
                    if (stream != null)
                    {
                        using var ms = new MemoryStream();
                        stream.CopyTo(ms);
                        resolvedName = withExt;
                        sourceText = BinaryBasDecoder.DecodeBas(ms.ToArray()).Text;
                        return true;
                    }
                }
            }

            return false;
        }

        public void OnProgramChained(string programName, string sourceText)
        {
            SetActiveProgramName(programName);
            SyncFilesToDisk();
        }

        public void LogEvent(string message) { }

        private static string LocateDrivesDirectory()
        {
            string besideExe = Path.Combine(AppContext.BaseDirectory, ""drives"");
            if (Directory.Exists(besideExe)) return besideExe;
            string inCwd = Path.Combine(Environment.CurrentDirectory, ""drives"");
            if (Directory.Exists(inCwd)) return inCwd;
            return besideExe;
        }

        private void LoadDrivesFromDisk()
        {
            if (string.IsNullOrEmpty(_drivesRoot) || !Directory.Exists(_drivesRoot)) return;
            foreach (var driveDir in Directory.GetDirectories(_drivesRoot))
            {
                string folder = Path.GetFileName(driveDir);
                if (string.IsNullOrEmpty(folder) || folder.Length != 1 || !char.IsLetter(folder[0])) continue;
                char letter = char.ToUpperInvariant(folder[0]);
                if (letter != 'A' && letter != 'C' && letter != 'D')
                {
                    FileSystem.MountDrive(letter, $""DRIVE_{letter}"", VirtualDriveType.HardDisk, 41943040);
                }

                foreach (var dir in Directory.GetDirectories(driveDir, ""*"", SearchOption.AllDirectories))
                {
                    string relDir = Path.GetRelativePath(driveDir, dir).Replace('/', '\\');
                    FileSystem.CreateDirectory($""{letter}:\\{relDir}"");
                }

                foreach (var file in Directory.GetFiles(driveDir, ""*"", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(driveDir, file).Replace('/', '\\');
                    string dosPath = $""{letter}:\\{rel}"";
                    byte[] bytes = File.ReadAllBytes(file);
                    FileSystem.WriteFile(dosPath, bytes, ClassifyFile(file));
                }
            }
        }

        private void EnsureEmbeddedSourcesInVfs()
        {
            var asm = Assembly.GetExecutingAssembly();
            const string marker = "".source."";
            foreach (var resName in asm.GetManifestResourceNames())
            {
                int idx = resName.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;
                string fileName = resName[(idx + marker.Length)..];
                if (string.IsNullOrWhiteSpace(fileName)) continue;
                if (FileSystem.TryGetFile(fileName, out _)) continue;
                using var st = asm.GetManifestResourceStream(resName);
                if (st == null) continue;
                using var ms = new MemoryStream();
                st.CopyTo(ms);
                FileSystem.WriteFile($""C:\\QBASIC\\{fileName}"", ms.ToArray(), ClassifyFile(fileName));
            }
        }

        private void SetInitialDosDirectory(string initialDosDir)
        {
            string dir = string.IsNullOrWhiteSpace(initialDosDir) ? ""\\QBASIC"" : initialDosDir.Replace('/', '\\');
            if (!dir.StartsWith(""\\"")) dir = ""\\"" + dir;
            FileSystem.CreateDirectory($""C:{dir}"");
            FileSystem.SetWorkingLocation('C', dir);
        }

        public void SyncFilesToDisk()
        {
            if (string.IsNullOrEmpty(_drivesRoot)) return;
            try
            {
                foreach (var entry in FileSystem.GetAllFiles())
                {
                    string relDir = (entry.Directory ?? ""\\"").Trim('\\').Replace('\\', Path.DirectorySeparatorChar);
                    string targetDir = string.IsNullOrEmpty(relDir)
                        ? Path.Combine(_drivesRoot, entry.DriveLetter.ToString())
                        : Path.Combine(_drivesRoot, entry.DriveLetter.ToString(), relDir);
                    Directory.CreateDirectory(targetDir);
                    string targetFile = Path.Combine(targetDir, entry.FileName);
                    byte[] data = entry.Content ?? Array.Empty<byte>();
                    if (!File.Exists(targetFile) || new FileInfo(targetFile).Length != data.Length)
                    {
                        File.WriteAllBytes(targetFile, data);
                    }
                    else
                    {
                        byte[] existing = File.ReadAllBytes(targetFile);
                        if (!existing.AsSpan().SequenceEqual(data))
                            File.WriteAllBytes(targetFile, data);
                    }
                }
            }
            catch { }
        }

        private static string ClassifyFile(string path)
        {
            string ext = Path.GetExtension(path ?? string.Empty).ToUpperInvariant();
            return ext switch
            {
                "".BAS"" => ""Program"",
                "".BI"" or "".QLB"" => ""Library"",
                "".BMP"" or "".PCX"" or "".GIF"" or "".PNG"" or "".JPG"" or "".SPR"" or "".SQR"" or "".SSH"" => ""Image"",
                "".MID"" or "".WAV"" => ""Audio"",
                _ => ""Data""
            };
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Screen.Changed -= OnScreenChanged;
            StopMidi();
            StopPcm();
            StopSpeaker();
            SyncFilesToDisk();
            _crtWindow?.Dispose();
            _crtWindow = null;
            if (_timerPeriodActive && OperatingSystem.IsWindows())
            {
                _timerPeriodActive = false;
                try { timeEndPeriod(1); } catch { }
            }
        }
    }
}
";

        public static string GenerateNativeWin32CrtWindow() =>
@"using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using stoves3.basInt.csharp.core;

namespace GeneratedQBasicApp
{
    /// <summary>
    /// Zero-dependency Win32 GDI/User32 native CRT display window for Windows.
    /// Renders both SCREEN 0 text mode (via VgaBitmapFont) and SCREEN 1..13 graphics modes
    /// (including 640x480 SCREEN 12 and 320x200 SCREEN 13) with 4:3 aspect-ratio lock,
    /// double-buffered nearest-neighbor StretchDIBits, IBM PC keyboard scancodes + Alt+###,
    /// INT 33h mouse coordinates, F11 fullscreen, and F12 scanlines.
    /// </summary>
    internal sealed class NativeWin32CrtWindow : IDisposable
    {
        private readonly StandaloneQBasicHost _host;
        private readonly Action _onClosed;
        private readonly WndProcDelegate _wndProcDelegate;
        private readonly ManualResetEventSlim _createdEvent = new(false);
        private Thread _uiThread;
        private IntPtr _hwnd = IntPtr.Zero;
        private string _title;
        private volatile bool _scanlines;
        private volatile bool _dirty = true;
        private volatile bool _closed;
        private long _lastVersion = -1;
        private bool _lastBlinkOn;
        private byte[] _bgraBuffer = Array.Empty<byte>();
        private int _bufW, _bufH;
        private IntPtr _backDc = IntPtr.Zero;
        private IntPtr _backBmp = IntPtr.Zero;
        private IntPtr _oldBmp = IntPtr.Zero;
        private int _backW, _backH;
        private int _crtLeft, _crtTop, _crtWidth = 960, _crtHeight = 720;
        private int _mouseButtons;
        private string _altCodeBuffer = string.Empty;
        private bool _isFullscreen;
        private RECT _savedWindowRect;
        private int _savedStyle;

        public bool IsClosed => _closed;

        public NativeWin32CrtWindow(StandaloneQBasicHost host, string title, bool scanlines, Action onClosed)
        {
            _host = host;
            _title = title ?? ""RetroQB CRT"";
            _scanlines = scanlines;
            _onClosed = onClosed;
            _wndProcDelegate = WndProc;
        }

        public void Start()
        {
            if (!OperatingSystem.IsWindows()) return;
            _uiThread = new Thread(RunMessageLoop)
            {
                IsBackground = false,
                Name = ""RetroQB.Win32CrtWindow""
            };
            try { _uiThread.SetApartmentState(ApartmentState.STA); } catch { }
            _uiThread.Start();
            _createdEvent.Wait(TimeSpan.FromSeconds(5));
        }

        public void NotifyFrameDirty()
        {
            _dirty = true;
        }

        public void SetTitle(string title)
        {
            _title = title ?? ""RetroQB CRT"";
            IntPtr h = _hwnd;
            if (h != IntPtr.Zero && !_closed)
            {
                try { SetWindowTextW(h, _title); } catch { }
            }
        }

        public void Dispose()
        {
            IntPtr h = _hwnd;
            if (h != IntPtr.Zero && !_closed)
            {
                try { PostMessageW(h, WM_CLOSE, UIntPtr.Zero, IntPtr.Zero); } catch { }
            }
            if (_uiThread != null && _uiThread.IsAlive && Thread.CurrentThread != _uiThread)
            {
                _uiThread.Join(1500);
            }
            _createdEvent.Dispose();
        }

        private void RunMessageLoop()
        {
            string className = ""RetroQbCrtWnd_"" + Guid.NewGuid().ToString(""N"");
            IntPtr hInstance = GetModuleHandleW(null);

            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                style = CS_HREDRAW | CS_VREDRAW,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInstance,
                hCursor = LoadCursorW(IntPtr.Zero, (IntPtr)IDC_ARROW),
                hbrBackground = IntPtr.Zero,
                lpszClassName = className
            };

            RegisterClassExW(ref wc);

            const int initClientW = 960;
            const int initClientH = 720;
            var rect = new RECT { Left = 0, Top = 0, Right = initClientW, Bottom = initClientH };
            AdjustWindowRectEx(ref rect, WS_OVERLAPPEDWINDOW, false, 0);
            int winW = rect.Right - rect.Left;
            int winH = rect.Bottom - rect.Top;

            int screenW = GetSystemMetrics(SM_CXSCREEN);
            int screenH = GetSystemMetrics(SM_CYSCREEN);
            int posX = Math.Max(0, (screenW - winW) / 2);
            int posY = Math.Max(0, (screenH - winH) / 2);

            _hwnd = CreateWindowExW(
                0,
                className,
                _title,
                WS_OVERLAPPEDWINDOW | WS_VISIBLE,
                posX,
                posY,
                winW,
                winH,
                IntPtr.Zero,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (_hwnd == IntPtr.Zero)
            {
                _closed = true;
                _createdEvent.Set();
                return;
            }

            SetTimer(_hwnd, (UIntPtr)1, 16, IntPtr.Zero);
            ShowWindow(_hwnd, SW_SHOW);
            UpdateWindow(_hwnd);
            SetForegroundWindow(_hwnd);
            _createdEvent.Set();

            while (GetMessageW(out MSG msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }

            _closed = true;
            _hwnd = IntPtr.Zero;
            try { UnregisterClassW(className, hInstance); } catch { }
            _onClosed?.Invoke();
        }

        private IntPtr WndProc(IntPtr hwnd, uint msg, UIntPtr wParam, IntPtr lParam)
        {
            switch (msg)
            {
                case WM_ERASEBKGND:
                    return (IntPtr)1;

                case WM_TIMER:
                {
                    long ver = _host.Screen.Version;
                    bool blink = ((Environment.TickCount64 / 450) & 1) == 0;
                    if (_dirty || ver != _lastVersion || (! _host.Screen.IsGraphicsMode && blink != _lastBlinkOn))
                    {
                        _dirty = false;
                        _lastVersion = ver;
                        _lastBlinkOn = blink;
                        InvalidateRect(hwnd, IntPtr.Zero, false);
                    }
                    return IntPtr.Zero;
                }

                case WM_PAINT:
                    PaintFrame(hwnd);
                    return IntPtr.Zero;

                case WM_KEYDOWN:
                case WM_SYSKEYDOWN:
                    return HandleKeyDown(hwnd, msg, (int)wParam, lParam);

                case WM_KEYUP:
                case WM_SYSKEYUP:
                    return HandleKeyUp(hwnd, msg, (int)wParam, lParam);

                case WM_CHAR:
                    HandleChar((char)(int)wParam);
                    return IntPtr.Zero;

                case WM_MOUSEMOVE:
                case WM_LBUTTONDOWN:
                case WM_LBUTTONUP:
                case WM_RBUTTONDOWN:
                case WM_RBUTTONUP:
                case WM_MBUTTONDOWN:
                case WM_MBUTTONUP:
                    HandleMouse(msg, lParam);
                    return IntPtr.Zero;

                case WM_KILLFOCUS:
                    _altCodeBuffer = string.Empty;
                    return IntPtr.Zero;

                case WM_CLOSE:
                    KillTimer(hwnd, (UIntPtr)1);
                    DestroyWindow(hwnd);
                    return IntPtr.Zero;

                case WM_DESTROY:
                    ReleaseBackBuffer();
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }

            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private void ReleaseBackBuffer()
        {
            if (_backDc != IntPtr.Zero)
            {
                if (_oldBmp != IntPtr.Zero) { SelectObject(_backDc, _oldBmp); _oldBmp = IntPtr.Zero; }
                if (_backBmp != IntPtr.Zero) { DeleteObject(_backBmp); _backBmp = IntPtr.Zero; }
                DeleteDC(_backDc);
                _backDc = IntPtr.Zero;
            }
            _backW = 0;
            _backH = 0;
        }

        private void PaintFrame(IntPtr hwnd)
        {
            IntPtr hdc = BeginPaint(hwnd, out PAINTSTRUCT ps);
            if (hdc == IntPtr.Zero) return;

            try
            {
                GetClientRect(hwnd, out RECT client);
                int cw = Math.Max(1, client.Right - client.Left);
                int ch = Math.Max(1, client.Bottom - client.Top);

                RenderScreenToBgra(out int srcW, out int srcH);

                // Letterboxed 4:3 viewport
                int dstW = cw;
                int dstH = (int)Math.Round(cw * 3.0 / 4.0);
                if (dstH > ch)
                {
                    dstH = ch;
                    dstW = (int)Math.Round(ch * 4.0 / 3.0);
                }
                int dstX = (cw - dstW) / 2;
                int dstY = (ch - dstH) / 2;
                _crtLeft = dstX; _crtTop = dstY; _crtWidth = Math.Max(1, dstW); _crtHeight = Math.Max(1, dstH);

                if (_backDc == IntPtr.Zero || _backW != cw || _backH != ch)
                {
                    ReleaseBackBuffer();
                    _backDc = CreateCompatibleDC(hdc);
                    _backBmp = CreateCompatibleBitmap(hdc, cw, ch);
                    _oldBmp = SelectObject(_backDc, _backBmp);
                    _backW = cw;
                    _backH = ch;
                }

                var fullRect = new RECT { Left = 0, Top = 0, Right = cw, Bottom = ch };
                FillRect(_backDc, ref fullRect, GetStockObject(BLACK_BRUSH));

                if (srcW > 0 && srcH > 0 && _bgraBuffer.Length >= srcW * srcH * 4)
                {
                    var bmi = new BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                        biWidth = srcW,
                        biHeight = -srcH, // top-down DIB
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = BI_RGB
                    };

                    SetStretchBltMode(_backDc, COLORONCOLOR);
                    StretchDIBits(
                        _backDc,
                        dstX, dstY, dstW, dstH,
                        0, 0, srcW, srcH,
                        _bgraBuffer,
                        ref bmi,
                        DIB_RGB_COLORS,
                        SRCCOPY);
                }

                BitBlt(hdc, 0, 0, cw, ch, _backDc, 0, 0, SRCCOPY);
            }
            finally
            {
                EndPaint(hwnd, ref ps);
            }
        }

        private void RenderScreenToBgra(out int w, out int h)
        {
            var snap = _host.Screen.SnapshotGraphicsFrame(_host.Config, includePixels: true, includePalette: true);
            if (snap.IsGraphicsMode && snap.Width > 0 && snap.Height > 0 && snap.Pixels.Length >= snap.Width * snap.Height)
            {
                w = snap.Width;
                h = snap.Height;
                EnsureBuffer(w, h);
                var px = snap.Pixels;
                var pal = snap.PaletteRgb;
                bool scan = _scanlines;

                for (int y = 0; y < h; y++)
                {
                    bool dimRow = scan && ((y & 1) == 1);
                    int rowOff = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int idx = px[rowOff + x] * 3;
                        byte r = pal[idx];
                        byte g = pal[idx + 1];
                        byte b = pal[idx + 2];
                        if (dimRow)
                        {
                            r = (byte)(r * 4 / 5);
                            g = (byte)(g * 4 / 5);
                            b = (byte)(b * 4 / 5);
                        }
                        int dst = (rowOff + x) * 4;
                        _bgraBuffer[dst] = b;
                        _bgraBuffer[dst + 1] = g;
                        _bgraBuffer[dst + 2] = r;
                        _bgraBuffer[dst + 3] = 255;
                    }
                }
                return;
            }

            // Text Mode (SCREEN 0): rasterize via authentic IBM PC VGA 8x8 bitmap font (doubled vertically to 8x16)
            var cells = _host.Screen.SnapshotCells();
            int rows = Math.Max(1, cells.GetLength(0));
            int cols = Math.Max(1, cells.GetLength(1));
            int charW = cols <= 40 ? 16 : 8;
            int charH = 16;
            w = cols * charW;
            h = rows * charH;
            EnsureBuffer(w, h);

            bool blinkOn = ((Environment.TickCount64 / 450) & 1) == 0;
            bool showCursor = (_host.Screen.CursorVisible || _host.IsWaitingForLineInput) && blinkOn;
            int curR = Math.Clamp(_host.Screen.CursorRow - 1, 0, rows - 1);
            int curC = Math.Clamp(_host.Screen.CursorCol - 1, 0, cols - 1);
            bool scanText = _scanlines;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    var cell = cells[r, c];
                    byte[] glyph = VgaBitmapFont.GetGlyph8x8(cell.Character == '\0' ? ' ' : cell.Character);
                    (byte fgR, byte fgG, byte fgB) = ResolveVgaColor(cell.Foreground);
                    (byte bgR, byte bgG, byte bgB) = ResolveVgaColor(cell.Background & 0x07);
                    bool hideGlyph = cell.Blink && !blinkOn;
                    bool isCur = showCursor && r == curR && c == curC;

                    int baseX = c * charW;
                    int baseY = r * charH;
                    for (int gy = 0; gy < 8; gy++)
                    {
                        byte bits = hideGlyph ? (byte)0 : glyph[gy];
                        for (int dy = 0; dy < 2; dy++)
                        {
                            int py = baseY + gy * 2 + dy;
                            bool cursorLine = isCur && (gy == 6 || gy == 7);
                            bool dim = scanText && ((py & 1) == 1);
                            int rowDst = py * w;
                            for (int gx = 0; gx < 8; gx++)
                            {
                                bool on = cursorLine || ((bits & (0x80 >> gx)) != 0);
                                byte pr = on ? fgR : bgR;
                                byte pg = on ? fgG : bgG;
                                byte pb = on ? fgB : bgB;
                                if (dim) { pr = (byte)(pr * 4 / 5); pg = (byte)(pg * 4 / 5); pb = (byte)(pb * 4 / 5); }
                                if (charW == 16)
                                {
                                    int d0 = (rowDst + baseX + gx * 2) * 4;
                                    _bgraBuffer[d0] = pb; _bgraBuffer[d0 + 1] = pg; _bgraBuffer[d0 + 2] = pr; _bgraBuffer[d0 + 3] = 255;
                                    _bgraBuffer[d0 + 4] = pb; _bgraBuffer[d0 + 5] = pg; _bgraBuffer[d0 + 6] = pr; _bgraBuffer[d0 + 7] = 255;
                                }
                                else
                                {
                                    int d0 = (rowDst + baseX + gx) * 4;
                                    _bgraBuffer[d0] = pb; _bgraBuffer[d0 + 1] = pg; _bgraBuffer[d0 + 2] = pr; _bgraBuffer[d0 + 3] = 255;
                                }
                            }
                        }
                    }
                }
            }
        }

        private void EnsureBuffer(int w, int h)
        {
            int needed = w * h * 4;
            if (_bgraBuffer.Length < needed || _bufW != w || _bufH != h)
            {
                _bgraBuffer = new byte[needed];
                _bufW = w;
                _bufH = h;
            }
        }

        private static (byte R, byte G, byte B) ResolveVgaColor(int idx) => (((idx % 16) + 16) % 16) switch
        {
            0 => (0x00, 0x00, 0x00),
            1 => (0x00, 0x00, 0xAA),
            2 => (0x00, 0xAA, 0x00),
            3 => (0x00, 0xAA, 0xAA),
            4 => (0xAA, 0x00, 0x00),
            5 => (0xAA, 0x00, 0xAA),
            6 => (0xAA, 0x55, 0x00),
            7 => (0xAA, 0xAA, 0xAA),
            8 => (0x55, 0x55, 0x55),
            9 => (0x55, 0x55, 0xFF),
            10 => (0x55, 0xFF, 0x55),
            11 => (0x55, 0xFF, 0xFF),
            12 => (0xFF, 0x55, 0x55),
            13 => (0xFF, 0x55, 0xFF),
            14 => (0xFF, 0xFF, 0x55),
            _ => (0xFF, 0xFF, 0xFF)
        };

        private IntPtr HandleKeyDown(IntPtr hwnd, uint msg, int vk, IntPtr lParam)
        {
            int scancode = (int)(((long)lParam >> 16) & 0xFF);
            _host.SetRawScanCode(scancode, isDown: true);

            bool shift = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
            bool ctrl = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
            bool alt = (GetKeyState(VK_MENU) & 0x8000) != 0 || msg == WM_SYSKEYDOWN;
            _host.UpdateKeyModifiers(shift, ctrl, alt);

            if (vk == VK_F4 && alt) return DefWindowProcW(hwnd, msg, (UIntPtr)vk, lParam);
            if (vk == VK_F11) { ToggleFullscreen(hwnd); return IntPtr.Zero; }
            if (vk == VK_F12) { _scanlines = !_scanlines; _dirty = true; return IntPtr.Zero; }

            if (alt && !ctrl)
            {
                if (TryGetDigitFromVk(vk, out char digit))
                {
                    if (_altCodeBuffer.Length < 3) _altCodeBuffer += digit;
                    return IntPtr.Zero;
                }
                if (vk == VK_MENU) return IntPtr.Zero;
                _altCodeBuffer = string.Empty;

                if (vk >= 'A' && vk <= 'Z')
                {
                    int altScan = ((char)vk) switch
                    {
                        'Q' => 16, 'W' => 17, 'E' => 18, 'R' => 19, 'T' => 20, 'Y' => 21, 'U' => 22, 'I' => 23, 'O' => 24, 'P' => 25,
                        'A' => 30, 'S' => 31, 'D' => 32, 'F' => 33, 'G' => 34, 'H' => 35, 'J' => 36, 'K' => 37, 'L' => 38,
                        'Z' => 44, 'X' => 45, 'C' => 46, 'V' => 47, 'B' => 48, 'N' => 49, 'M' => 50,
                        _ => 0
                    };
                    if (altScan > 0) { _host.SendKey(""\0"" + (char)altScan); return IntPtr.Zero; }
                }
            }

            string special = vk switch
            {
                VK_RETURN => ""\r"",
                VK_ESCAPE => ""\x1B"",
                VK_BACK => ""\b"",
                VK_TAB => ""\t"",
                VK_UP => ""\0H"",
                VK_DOWN => ""\0P"",
                VK_LEFT => ""\0K"",
                VK_RIGHT => ""\0M"",
                VK_HOME => ""\0G"",
                VK_END => ""\0O"",
                VK_PRIOR => ""\0I"",
                VK_NEXT => ""\0Q"",
                VK_DELETE => ""\0S"",
                VK_INSERT => ""\0R"",
                VK_F1 => ""\0;"",
                VK_F2 => ""\0<"",
                VK_F3 => ""\0="",
                VK_F4 => ""\0>"",
                VK_F5 => ""\0?"",
                VK_F6 => ""\0@"",
                VK_F7 => ""\0A"",
                VK_F8 => ""\0B"",
                VK_F9 => ""\0C"",
                VK_F10 => ""\0D"",
                _ => null
            };
            if (special != null)
            {
                _host.SendKey(special);
                return IntPtr.Zero;
            }

            return msg == WM_SYSKEYDOWN ? IntPtr.Zero : DefWindowProcW(hwnd, msg, (UIntPtr)vk, lParam);
        }

        private IntPtr HandleKeyUp(IntPtr hwnd, uint msg, int vk, IntPtr lParam)
        {
            int scancode = (int)(((long)lParam >> 16) & 0xFF);
            _host.SetRawScanCode(scancode, isDown: false);

            bool shift = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
            bool ctrl = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
            bool alt = (GetKeyState(VK_MENU) & 0x8000) != 0;
            _host.UpdateKeyModifiers(shift, ctrl, alt);

            if ((vk == VK_MENU || !alt) && _altCodeBuffer.Length > 0)
            {
                string buf = _altCodeBuffer;
                _altCodeBuffer = string.Empty;
                if (int.TryParse(buf, NumberStyles.None, CultureInfo.InvariantCulture, out int code))
                    _host.SendCharCode(code);
            }

            return msg == WM_SYSKEYUP ? IntPtr.Zero : DefWindowProcW(hwnd, msg, (UIntPtr)vk, lParam);
        }

        private void HandleChar(char ch)
        {
            if (ch == '\r' || ch == '\n' || ch == '\b' || ch == '\t' || ch == '\x1B') return;
            if (_altCodeBuffer.Length > 0) return;
            if (ch >= 32)
            {
                _host.SendKey(ch.ToString());
            }
        }

        private void HandleMouse(uint msg, IntPtr lParam)
        {
            int x = (short)(lParam.ToInt64() & 0xFFFF);
            int y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
            switch (msg)
            {
                case WM_LBUTTONDOWN: _mouseButtons |= 1; break;
                case WM_LBUTTONUP: _mouseButtons &= ~1; break;
                case WM_RBUTTONDOWN: _mouseButtons |= 2; break;
                case WM_RBUTTONUP: _mouseButtons &= ~2; break;
                case WM_MBUTTONDOWN: _mouseButtons |= 4; break;
                case WM_MBUTTONUP: _mouseButtons &= ~4; break;
            }
            double nx = (x - _crtLeft) / (double)Math.Max(1, _crtWidth);
            double ny = (y - _crtTop) / (double)Math.Max(1, _crtHeight);
            _host.UpdateMouse(nx, ny, _mouseButtons);
        }

        private void ToggleFullscreen(IntPtr hwnd)
        {
            if (!_isFullscreen)
            {
                _savedStyle = GetWindowLongW(hwnd, GWL_STYLE);
                GetWindowRect(hwnd, out _savedWindowRect);
                int sw = GetSystemMetrics(SM_CXSCREEN);
                int sh = GetSystemMetrics(SM_CYSCREEN);
                SetWindowLongW(hwnd, GWL_STYLE, (_savedStyle & ~WS_OVERLAPPEDWINDOW) | WS_POPUP | WS_VISIBLE);
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, sw, sh, SWP_FRAMECHANGED);
                _isFullscreen = true;
            }
            else
            {
                SetWindowLongW(hwnd, GWL_STYLE, _savedStyle);
                SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    _savedWindowRect.Left,
                    _savedWindowRect.Top,
                    _savedWindowRect.Right - _savedWindowRect.Left,
                    _savedWindowRect.Bottom - _savedWindowRect.Top,
                    SWP_FRAMECHANGED);
                _isFullscreen = false;
            }
            _dirty = true;
        }

        private static bool TryGetDigitFromVk(int vk, out char digit)
        {
            if (vk >= '0' && vk <= '9') { digit = (char)vk; return true; }
            if (vk >= VK_NUMPAD0 && vk <= VK_NUMPAD9) { digit = (char)('0' + (vk - VK_NUMPAD0)); return true; }
            digit = '\0';
            return false;
        }

        #region Win32 Interop

        private const uint CS_VREDRAW = 0x0001;
        private const uint CS_HREDRAW = 0x0002;
        private const int WS_OVERLAPPEDWINDOW = 0x00CF0000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_VISIBLE = 0x10000000;
        private const int GWL_STYLE = -16;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const int SW_SHOW = 5;
        private const int IDC_ARROW = 32512;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int BLACK_BRUSH = 4;
        private const int COLORONCOLOR = 3;
        private const uint BI_RGB = 0;
        private const uint DIB_RGB_COLORS = 0;
        private const uint SRCCOPY = 0x00CC0020;

        private const uint WM_DESTROY = 0x0002;
        private const uint WM_KILLFOCUS = 0x0008;
        private const uint WM_PAINT = 0x000F;
        private const uint WM_CLOSE = 0x0010;
        private const uint WM_ERASEBKGND = 0x0014;
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;
        private const uint WM_SYSKEYDOWN = 0x0104;
        private const uint WM_SYSKEYUP = 0x0105;
        private const uint WM_TIMER = 0x0113;
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;
        private const uint WM_RBUTTONDOWN = 0x0204;
        private const uint WM_RBUTTONUP = 0x0205;
        private const uint WM_MBUTTONDOWN = 0x0207;
        private const uint WM_MBUTTONUP = 0x0208;

        private const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D;
        private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_ESCAPE = 0x1B;
        private const int VK_PRIOR = 0x21, VK_NEXT = 0x22, VK_END = 0x23, VK_HOME = 0x24;
        private const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;
        private const int VK_INSERT = 0x2D, VK_DELETE = 0x2E;
        private const int VK_NUMPAD0 = 0x60, VK_NUMPAD9 = 0x69;
        private const int VK_F1 = 0x70, VK_F2 = 0x71, VK_F3 = 0x72, VK_F4 = 0x73, VK_F5 = 0x74;
        private const int VK_F6 = 0x75, VK_F7 = 0x76, VK_F8 = 0x77, VK_F9 = 0x78, VK_F10 = 0x79;
        private const int VK_F11 = 0x7A, VK_F12 = 0x7B;

        private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, UIntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEXW
        {
            public uint cbSize;
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszMenuName;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public UIntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public int fErase;
            public RECT rcPaint;
            public int fRestore;
            public int fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [DllImport(""kernel32.dll"", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern bool UnregisterClassW(string lpClassName, IntPtr hInstance);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowExW(
            uint dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
            int x, int y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint Msg, UIntPtr wParam, IntPtr lParam);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport(""user32.dll"")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport(""user32.dll"")]
        private static extern void PostQuitMessage(int nExitCode);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern bool PostMessageW(IntPtr hWnd, uint Msg, UIntPtr wParam, IntPtr lParam);

        [DllImport(""user32.dll"")]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport(""user32.dll"")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport(""user32.dll"")]
        private static extern bool UpdateWindow(IntPtr hWnd);

        [DllImport(""user32.dll"")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowTextW(IntPtr hWnd, string lpString);

        [DllImport(""user32.dll"")]
        private static extern UIntPtr SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

        [DllImport(""user32.dll"")]
        private static extern bool KillTimer(IntPtr hWnd, UIntPtr uIDEvent);

        [DllImport(""user32.dll"")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport(""user32.dll"")]
        private static extern IntPtr BeginPaint(IntPtr hwnd, out PAINTSTRUCT lpPaint);

        [DllImport(""user32.dll"")]
        private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport(""user32.dll"")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport(""user32.dll"")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport(""user32.dll"")]
        private static extern bool AdjustWindowRectEx(ref RECT lpRect, int dwStyle, bool bMenu, uint dwExStyle);

        [DllImport(""user32.dll"")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

        [DllImport(""user32.dll"")]
        private static extern short GetKeyState(int nVirtKey);

        [DllImport(""user32.dll"")]
        private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

        [DllImport(""user32.dll"", CharSet = CharSet.Unicode)]
        private static extern int SetWindowLongW(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport(""user32.dll"")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport(""gdi32.dll"")]
        private static extern IntPtr GetStockObject(int fnObject);

        [DllImport(""gdi32.dll"")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport(""gdi32.dll"")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport(""gdi32.dll"")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport(""gdi32.dll"")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport(""gdi32.dll"")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport(""gdi32.dll"")]
        private static extern int SetStretchBltMode(IntPtr hdc, int iStretchMode);

        [DllImport(""gdi32.dll"")]
        private static extern int StretchDIBits(
            IntPtr hdc, int xDest, int yDest, int DestWidth, int DestHeight,
            int xSrc, int ySrc, int SrcWidth, int SrcHeight,
            byte[] lpBits, ref BITMAPINFOHEADER lpbmi, uint iUsage, uint rop);

        [DllImport(""gdi32.dll"")]
        private static extern bool BitBlt(
            IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);

        #endregion
    }
}
";

        public static string GenerateConsoleRenderer() =>
@"using System;
using System.Text;
using stoves3.basInt.csharp.core;

namespace GeneratedQBasicApp
{
    /// <summary>
    /// Cross-platform console renderer:
    /// - SCREEN 0 text mode: 16-color CP437 grid directly in System.Console
    /// - SCREEN 1..13 graphics fallback (non-Windows or --ansi): 24-bit ANSI true-color half-blocks
    /// </summary>
    internal sealed class ConsoleRenderer
    {
        private readonly VirtualScreenBuffer _screen;
        private readonly SystemConfig _config;
        private readonly object _renderLock = new();
        private long _lastVersion = -1;
        private long _lastRenderTick;

        public ConsoleRenderer(VirtualScreenBuffer screen, SystemConfig config)
        {
            _screen = screen;
            _config = config;
        }

        public void RenderIfNeeded(bool allowAnsiGraphics, bool force = false)
        {
            if (Console.IsOutputRedirected) return;
            long ver = _screen.Version;
            if (!force && ver == _lastVersion) return;

            long now = Environment.TickCount64;
            if (!force && now - _lastRenderTick < 33) return;

            lock (_renderLock)
            {
                if (!force && _screen.Version == _lastVersion) return;
                _lastVersion = _screen.Version;
                _lastRenderTick = now;

                if (_screen.IsGraphicsMode)
                {
                    if (allowAnsiGraphics)
                    {
                        RenderAnsiGraphicsInteractive();
                    }
                }
                else
                {
                    RenderTextMode();
                }
            }
        }

        public void RenderAnsiGraphicsFrameToStdout()
        {
            var snap = _screen.SnapshotGraphicsFrame(_config, includePixels: true, includePalette: true);
            if (!snap.IsGraphicsMode || snap.Width <= 0 || snap.Height <= 0 || snap.Pixels.Length < snap.Width * snap.Height)
                return;
            Console.Write(BuildAnsiHalfBlockFrame(snap, targetCols: 80, targetRows: 25, homeCursor: false));
        }

        private void RenderAnsiGraphicsInteractive()
        {
            try
            {
                var snap = _screen.SnapshotGraphicsFrame(_config, includePixels: true, includePalette: true);
                if (!snap.IsGraphicsMode || snap.Width <= 0 || snap.Height <= 0 || snap.Pixels.Length < snap.Width * snap.Height)
                    return;

                int termCols = Math.Clamp(Console.WindowWidth, 40, 200);
                int termRows = Math.Clamp(Console.WindowHeight - 1, 16, 80);
                Console.Write(BuildAnsiHalfBlockFrame(snap, termCols, termRows, homeCursor: true));
            }
            catch { }
        }

        private static string BuildAnsiHalfBlockFrame(VirtualScreenBuffer.GraphicsFrameSnapshot snap, int targetCols, int targetRows, bool homeCursor)
        {
            int cols = Math.Min(targetCols, (int)Math.Round(targetRows * 2.0 * 4.0 / 3.0));
            int rows = Math.Min(targetRows, (int)Math.Round(cols * 3.0 / 8.0));
            cols = Math.Max(16, cols);
            rows = Math.Max(8, rows);

            var sb = new StringBuilder(cols * rows * 20);
            if (homeCursor) sb.Append(""\x1b[H"");

            var px = snap.Pixels;
            var pal = snap.PaletteRgb;
            int w = snap.Width;
            int h = snap.Height;

            for (int r = 0; r < rows; r++)
            {
                int yTop = Math.Min(h - 1, (int)((r * 2) * (long)h / (rows * 2)));
                int yBot = Math.Min(h - 1, (int)((r * 2 + 1) * (long)h / (rows * 2)));
                for (int c = 0; c < cols; c++)
                {
                    int x = Math.Min(w - 1, (int)(c * (long)w / cols));
                    int topIdx = px[yTop * w + x] * 3;
                    int botIdx = px[yBot * w + x] * 3;
                    sb.Append(""\x1b[38;2;"").Append(pal[topIdx]).Append(';').Append(pal[topIdx + 1]).Append(';').Append(pal[topIdx + 2])
                      .Append(""m\x1b[48;2;"").Append(pal[botIdx]).Append(';').Append(pal[botIdx + 1]).Append(';').Append(pal[botIdx + 2])
                      .Append(""m\u2580"");
                }
                sb.Append(""\x1b[0m\n"");
            }
            return sb.ToString();
        }

        private void RenderTextMode()
        {
            try
            {
                var cells = _screen.SnapshotCells();
                int maxRows = Math.Min(cells.GetLength(0), Math.Max(1, Console.BufferHeight - 1));
                int maxCols = Math.Min(cells.GetLength(1), Math.Max(1, Console.BufferWidth - 1));
                var run = new StringBuilder(maxCols);

                for (int r = 0; r < maxRows; r++)
                {
                    Console.SetCursorPosition(0, r);
                    int curFg = -1, curBg = -1;
                    run.Clear();
                    for (int c = 0; c < maxCols; c++)
                    {
                        var cell = cells[r, c];
                        int fg = cell.Foreground;
                        int bg = cell.Background & 0x07;
                        if (fg != curFg || bg != curBg)
                        {
                            if (run.Length > 0)
                            {
                                Console.Write(run.ToString());
                                run.Clear();
                            }
                            if (fg != curFg) { curFg = fg; Console.ForegroundColor = MapColor(curFg); }
                            if (bg != curBg) { curBg = bg; Console.BackgroundColor = MapColor(curBg); }
                        }
                        run.Append(cell.Character == '\0' ? ' ' : cell.Character);
                    }
                    if (run.Length > 0) Console.Write(run.ToString());
                }
                int curR = Math.Clamp(_screen.CursorRow - 1, 0, maxRows - 1);
                int curC = Math.Clamp(_screen.CursorCol - 1, 0, maxCols - 1);
                Console.SetCursorPosition(curC, curR);
            }
            catch { }
        }

        private static ConsoleColor MapColor(int idx) => (((idx % 16) + 16) % 16) switch
        {
            0 => ConsoleColor.Black,
            1 => ConsoleColor.DarkBlue,
            2 => ConsoleColor.DarkGreen,
            3 => ConsoleColor.DarkCyan,
            4 => ConsoleColor.DarkRed,
            5 => ConsoleColor.DarkMagenta,
            6 => ConsoleColor.DarkYellow,
            7 => ConsoleColor.Gray,
            8 => ConsoleColor.DarkGray,
            9 => ConsoleColor.Blue,
            10 => ConsoleColor.Green,
            11 => ConsoleColor.Cyan,
            12 => ConsoleColor.Red,
            13 => ConsoleColor.Magenta,
            14 => ConsoleColor.Yellow,
            _ => ConsoleColor.White
        };
    }
}
";
    }
}
