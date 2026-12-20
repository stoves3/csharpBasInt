using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.UI
{
    /// <summary>
    /// Cross-platform .NET 8 Console host implementing IQBasicHost for the CLI runner.
    /// Renders directly to System.Console while keeping VirtualScreenBuffer synchronized.
    /// </summary>
    public class ConsoleQBasicHost : IQBasicHost
    {
        public VirtualScreenBuffer Screen { get; } = new VirtualScreenBuffer(80, 25);
        public VirtualFileSystem FileSystem { get; } = new VirtualFileSystem();
        public SystemConfig Config { get; } = new SystemConfig();
        public PcSpeakerState Speaker { get; } = new PcSpeakerState();

        private readonly ConcurrentQueue<string> _queuedKeys = new ConcurrentQueue<string>();
        private long _lastRenderedVersion = -1;

        public ConsoleQBasicHost()
        {
            try { System.Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
            Screen.Changed += RenderDiff;
        }

        private void RenderDiff()
        {
            if (Screen.Version == _lastRenderedVersion) return;
            _lastRenderedVersion = Screen.Version;

            try
            {
                var cells = Screen.SnapshotCells();
                System.Console.SetCursorPosition(0, 0);
                int maxRows = Math.Min(Screen.Rows, Math.Max(1, System.Console.BufferHeight - 1));
                int maxCols = Math.Min(Screen.Columns, Math.Max(1, System.Console.BufferWidth - 1));

                for (int r = 0; r < maxRows; r++)
                {
                    System.Console.SetCursorPosition(0, r);
                    int currentFg = -1;
                    int currentBg = -1;
                    for (int c = 0; c < maxCols; c++)
                    {
                        var cell = cells[r, c];
                        if (cell.Foreground != currentFg)
                        {
                            currentFg = cell.Foreground;
                            System.Console.ForegroundColor = MapColor(currentFg);
                        }
                        if (cell.Background != currentBg)
                        {
                            currentBg = cell.Background;
                            System.Console.BackgroundColor = MapColor(currentBg);
                        }
                        System.Console.Write(cell.Character == '\0' ? ' ' : cell.Character);
                    }
                }
                int curR = Math.Clamp(Screen.CursorRow - 1, 0, maxRows - 1);
                int curC = Math.Clamp(Screen.CursorCol - 1, 0, maxCols - 1);
                System.Console.SetCursorPosition(curC, curR);
            }
            catch
            {
                // Non-interactive / redirected console fallback
            }
        }

        public string PollKey()
        {
            if (_queuedKeys.TryDequeue(out var q)) return q;
            try
            {
                if (!System.Console.IsInputRedirected && System.Console.KeyAvailable)
                {
                    var key = System.Console.ReadKey(intercept: true);
                    if (key.KeyChar != '\0') return key.KeyChar.ToString();
                }
            }
            catch { }
            return string.Empty;
        }

        public bool HasPendingKey()
        {
            if (!_queuedKeys.IsEmpty) return true;
            try
            {
                return !System.Console.IsInputRedirected && System.Console.KeyAvailable;
            }
            catch
            {
                return false;
            }
        }

        public Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                string line = System.Console.ReadLine() ?? string.Empty;
                Screen.WriteText(line, appendNewLine: true);
                return line;
            }, cancellationToken);
        }

        public async Task PlaySpeakerToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken)
        {
            int waitMs = tone.DurationMs + tone.GapMs;
            if (waitMs > 0)
            {
                await Task.Delay(waitMs, cancellationToken);
            }
        }

        public void LogEvent(string message)
        {
            // Quiet in console mode to avoid corrupting CRT display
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
