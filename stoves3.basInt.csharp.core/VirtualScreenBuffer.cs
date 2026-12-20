using System;
using System.Collections.Generic;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    public struct ScreenCell
    {
        public char Character { get; set; }
        public int Foreground { get; set; }
        public int Background { get; set; }
        public bool Blink { get; set; }

        public static ScreenCell Blank(int fg = 7, int bg = 0) => new ScreenCell
        {
            Character = ' ',
            Foreground = fg,
            Background = bg,
            Blink = false
        };
    }

    public class GraphicsDrawCommand
    {
        public string Kind { get; init; } // PSET, LINE, CIRCLE, CLS
        public double X1 { get; init; }
        public double Y1 { get; init; }
        public double X2 { get; init; }
        public double Y2 { get; init; }
        public double Radius { get; init; }
        public int ColorIndex { get; init; }
        public bool Filled { get; init; }
        public bool IsBox { get; init; }
    }

    /// <summary>
    /// Full virtual QBasic text + graphics screen buffer supporting 80x25 (and 40x25/80x43/80x50),
    /// 16-color attributes + blink bit (colors 16..31), 14-column print zones, scrolling,
    /// multiple video pages, and video memory telemetry.
    /// </summary>
    public class VirtualScreenBuffer
    {
        private readonly object _lock = new object();
        private ScreenCell[,] _cells;

        public int ScreenModeNumber { get; private set; } = 0;
        public int Columns { get; private set; } = 80;
        public int Rows { get; private set; } = 25;
        public int PixelWidth { get; private set; } = 640;
        public int PixelHeight { get; private set; } = 400;
        public bool IsGraphicsMode => ScreenModeNumber > 0;

        /// <summary>1-based cursor row (1..Rows).</summary>
        public int CursorRow { get; private set; } = 1;
        /// <summary>1-based cursor column (1..Columns).</summary>
        public int CursorCol { get; private set; } = 1;
        public bool CursorVisible { get; private set; } = true;

        public int CurrentForeground { get; private set; } = 7;
        public int CurrentBackground { get; private set; } = 0;
        public bool CurrentBlink { get; private set; } = false;

        public int ActivePage { get; private set; } = 0;
        public int VisualPage { get; private set; } = 0;
        public int TotalPages { get; private set; } = 1;

        public int ViewPrintTop { get; private set; } = 1;
        public int ViewPrintBottom { get; private set; } = 25;

        public long Version { get; private set; }
        public List<GraphicsDrawCommand> GraphicsCommands { get; } = new List<GraphicsDrawCommand>();

        public event Action Changed;

        public VirtualScreenBuffer(int columns = 80, int rows = 25)
        {
            Columns = columns;
            Rows = rows;
            ViewPrintBottom = rows;
            _cells = new ScreenCell[rows, columns];
            ClearInternal();
        }

        public void SetScreenMode(int mode, int colorSwitch = 0, int activePage = 0, int visualPage = 0)
        {
            lock (_lock)
            {
                ScreenModeNumber = mode;
                ActivePage = Math.Max(0, activePage);
                VisualPage = Math.Max(0, visualPage);

                switch (mode)
                {
                    case 0:
                        Columns = 80; Rows = 25; PixelWidth = 640; PixelHeight = 400; TotalPages = 4;
                        break;
                    case 1:
                        Columns = 40; Rows = 25; PixelWidth = 320; PixelHeight = 200; TotalPages = 1;
                        break;
                    case 2:
                        Columns = 80; Rows = 25; PixelWidth = 640; PixelHeight = 200; TotalPages = 1;
                        break;
                    case 3:
                        Columns = 80; Rows = 25; PixelWidth = 720; PixelHeight = 348; TotalPages = 2;
                        break;
                    case 7:
                        Columns = 40; Rows = 25; PixelWidth = 320; PixelHeight = 200; TotalPages = 8;
                        break;
                    case 8:
                        Columns = 80; Rows = 25; PixelWidth = 640; PixelHeight = 200; TotalPages = 4;
                        break;
                    case 9:
                    case 10:
                        Columns = 80; Rows = 25; PixelWidth = 640; PixelHeight = 350; TotalPages = 2;
                        break;
                    case 11:
                    case 12:
                        Columns = 80; Rows = 30; PixelWidth = 640; PixelHeight = 480; TotalPages = 1;
                        break;
                    case 13:
                        Columns = 40; Rows = 25; PixelWidth = 320; PixelHeight = 200; TotalPages = 1;
                        break;
                    default:
                        Columns = 80; Rows = 25; PixelWidth = 640; PixelHeight = 400; TotalPages = 1;
                        break;
                }

                ViewPrintTop = 1;
                ViewPrintBottom = Rows;
                _cells = new ScreenCell[Rows, Columns];
                GraphicsCommands.Clear();
                ClearInternal();
                Version++;
            }
            Changed?.Invoke();
        }

        public void SetWidth(int columns, int rows = 0)
        {
            lock (_lock)
            {
                if (columns == 40 || columns == 80) Columns = columns;
                if (rows == 25 || rows == 30 || rows == 43 || rows == 50 || rows == 60) Rows = rows;
                ViewPrintTop = 1;
                ViewPrintBottom = Rows;
                _cells = new ScreenCell[Rows, Columns];
                ClearInternal();
                Version++;
            }
            Changed?.Invoke();
        }

        public void SetViewPrint(int top, int bottom)
        {
            lock (_lock)
            {
                ViewPrintTop = Math.Clamp(top, 1, Rows);
                ViewPrintBottom = Math.Clamp(bottom, ViewPrintTop, Rows);
                CursorRow = ViewPrintTop;
                CursorCol = 1;
                Version++;
            }
            Changed?.Invoke();
        }

        public void SetColor(int? foreground, int? background = null)
        {
            lock (_lock)
            {
                if (foreground.HasValue)
                {
                    int fg = foreground.Value;
                    if (fg >= 16 && fg <= 31)
                    {
                        CurrentBlink = true;
                        CurrentForeground = fg - 16;
                    }
                    else
                    {
                        CurrentBlink = false;
                        CurrentForeground = ((fg % 16) + 16) % 16;
                    }
                }
                if (background.HasValue && background.Value >= 0)
                {
                    CurrentBackground = background.Value % 8;
                }
                Version++;
            }
            Changed?.Invoke();
        }

        public void Locate(int? row, int? col, bool? cursorVisible = null)
        {
            lock (_lock)
            {
                if (row.HasValue && row.Value > 0)
                    CursorRow = Math.Clamp(row.Value, 1, Rows);
                if (col.HasValue && col.Value > 0)
                    CursorCol = Math.Clamp(col.Value, 1, Columns);
                if (cursorVisible.HasValue)
                    CursorVisible = cursorVisible.Value;
                Version++;
            }
            Changed?.Invoke();
        }

        public void Cls()
        {
            lock (_lock)
            {
                ClearInternal();
                GraphicsCommands.Clear();
                Version++;
            }
            Changed?.Invoke();
        }

        private void ClearInternal()
        {
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    _cells[r, c] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                }
            }
            CursorRow = ViewPrintTop;
            CursorCol = 1;
        }

        /// <summary>
        /// Advances cursor to the next 14-column QBasic print zone (triggered by comma in PRINT).
        /// </summary>
        public void PrintZoneAdvance()
        {
            lock (_lock)
            {
                int currentZeroCol = CursorCol - 1;
                int nextZoneCol = ((currentZeroCol / 14) + 1) * 14;
                if (nextZoneCol >= Columns - 13)
                {
                    NewLineInternal();
                }
                else
                {
                    // Fill spaces up to next zone
                    int spaces = nextZoneCol - currentZeroCol;
                    for (int i = 0; i < spaces; i++)
                    {
                        WriteCharInternal(' ');
                    }
                }
                Version++;
            }
            Changed?.Invoke();
        }

        public void PrintTab(int column)
        {
            lock (_lock)
            {
                int target = Math.Clamp(column, 1, Columns);
                if (target < CursorCol) NewLineInternal();
                while (CursorCol < target) WriteCharInternal(' ');
                Version++;
            }
            Changed?.Invoke();
        }

        public void WriteText(string text, bool appendNewLine = false)
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(text))
                {
                    foreach (char rawCh in text)
                    {
                        char ch = (rawCh >= 1 && rawCh <= 31 && rawCh != '\r' && rawCh != '\n' && rawCh != '\b' && rawCh != '\t')
                            ? Cp437.ByteToUnicode((byte)rawCh)
                            : rawCh;
                        if (ch == '\r')
                        {
                            CursorCol = 1;
                        }
                        else if (ch == '\n')
                        {
                            NewLineInternal();
                        }
                        else if (ch == '\b')
                        {
                            if (CursorCol > 1)
                            {
                                CursorCol--;
                                _cells[CursorRow - 1, CursorCol - 1] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                            }
                        }
                        else
                        {
                            WriteCharInternal(ch);
                        }
                    }
                }
                if (appendNewLine)
                {
                    NewLineInternal();
                }
                Version++;
            }
            Changed?.Invoke();
        }

        public void AddGraphicsCommand(GraphicsDrawCommand cmd)
        {
            lock (_lock)
            {
                GraphicsCommands.Add(cmd);
                if (GraphicsCommands.Count > 2000) GraphicsCommands.RemoveAt(0);
                Version++;
            }
            Changed?.Invoke();
        }

        private void WriteCharInternal(char ch)
        {
            if (CursorRow < 1) CursorRow = 1;
            if (CursorRow > Rows) CursorRow = Rows;
            if (CursorCol < 1) CursorCol = 1;
            if (CursorCol > Columns)
            {
                NewLineInternal();
            }

            _cells[CursorRow - 1, CursorCol - 1] = new ScreenCell
            {
                Character = ch,
                Foreground = CurrentForeground,
                Background = CurrentBackground,
                Blink = CurrentBlink
            };

            CursorCol++;
            if (CursorCol > Columns)
            {
                NewLineInternal();
            }
        }

        private void NewLineInternal()
        {
            CursorCol = 1;
            if (CursorRow < ViewPrintBottom)
            {
                CursorRow++;
            }
            else
            {
                // Scroll viewport up by 1 line
                int topIdx = ViewPrintTop - 1;
                int botIdx = ViewPrintBottom - 1;
                for (int r = topIdx; r < botIdx; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        _cells[r, c] = _cells[r + 1, c];
                    }
                }
                for (int c = 0; c < Columns; c++)
                {
                    _cells[botIdx, c] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                }
                CursorRow = ViewPrintBottom;
            }
        }

        public ScreenCell[,] SnapshotCells()
        {
            lock (_lock)
            {
                var copy = new ScreenCell[Rows, Columns];
                Array.Copy(_cells, copy, _cells.Length);
                return copy;
            }
        }

        public string SnapshotPlainText()
        {
            lock (_lock)
            {
                var sb = new StringBuilder();
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        sb.Append(_cells[r, c].Character == '\0' ? ' ' : _cells[r, c].Character);
                    }
                    if (r < Rows - 1) sb.AppendLine();
                }
                return sb.ToString();
            }
        }

        public int CountNonBlankCells()
        {
            lock (_lock)
            {
                int count = 0;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Columns; c++)
                        if (_cells[r, c].Character != ' ' && _cells[r, c].Character != '\0')
                            count++;
                return count;
            }
        }

        public int CountBlinkingCells()
        {
            lock (_lock)
            {
                int count = 0;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Columns; c++)
                        if (_cells[r, c].Blink && _cells[r, c].Character != ' ' && _cells[r, c].Character != '\0')
                            count++;
                return count;
            }
        }

        /// <summary>
        /// Calculates authentic PC video memory bytes consumed by current mode & pages.
        /// In text mode 0, each cell takes 2 bytes (1 byte CP437 char + 1 byte attribute) = 4,000 bytes for 80x25.
        /// </summary>
        public int CalculateVideoMemoryBytes()
        {
            if (ScreenModeNumber == 0)
            {
                return Columns * Rows * 2 * Math.Max(1, TotalPages);
            }
            return ScreenModeNumber switch
            {
                1 or 2 => 16384,
                3 => 32768 * TotalPages,
                7 => 32000 * TotalPages,
                8 => 64000,
                9 or 10 => 112000,
                11 or 12 => 153600,
                13 => 64000,
                _ => 16384
            };
        }
    }
}
