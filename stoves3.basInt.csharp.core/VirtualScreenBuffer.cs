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
        public string Kind { get; init; } // PSET, PRESET, LINE, CIRCLE, CLS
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
    /// Authentic IBM PC / QBasic SCREEN mode hardware specification (Modes 0 through 13).
    /// </summary>
    public class ScreenModeSpec
    {
        public int Mode { get; init; }
        public bool IsGraphics { get; init; }
        public string ModeLabel { get; init; }
        public int PixelWidth { get; init; }
        public int PixelHeight { get; init; }
        public int TextColumns { get; init; }
        public int TextRows { get; init; }
        public string CharCellSize { get; init; }
        public int BitDepthBpp { get; init; }
        public int SimultaneousColors { get; init; }
        public int PaletteColors { get; init; }
        public int SupportedPages { get; init; }
        public int BytesPerPage { get; init; }
        public string SegmentAddress { get; init; }
        public string MemoryLayout { get; init; }
        public string RequiredAdapter { get; init; }

        public static ScreenModeSpec Get(int mode) => Specs.TryGetValue(mode, out var s) ? s : Specs[0];

        public static readonly IReadOnlyDictionary<int, ScreenModeSpec> Specs = new Dictionary<int, ScreenModeSpec>
        {
            [0] = new ScreenModeSpec
            {
                Mode = 0, IsGraphics = false, ModeLabel = "Text Mode (80×25 16-Color)",
                PixelWidth = 720, PixelHeight = 400, TextColumns = 80, TextRows = 25, CharCellSize = "9×16 px",
                BitDepthBpp = 4, SimultaneousColors = 16, PaletteColors = 16, SupportedPages = 4,
                BytesPerPage = 4000, SegmentAddress = "B800:0000",
                MemoryLayout = "Character + Attribute Pairs (2 B/cell)", RequiredAdapter = "MDA / CGA / EGA / VGA"
            },
            [1] = new ScreenModeSpec
            {
                Mode = 1, IsGraphics = true, ModeLabel = "CGA Medium-Res 4-Color Graphics",
                PixelWidth = 320, PixelHeight = 200, TextColumns = 40, TextRows = 25, CharCellSize = "8×8 px",
                BitDepthBpp = 2, SimultaneousColors = 4, PaletteColors = 16, SupportedPages = 1,
                BytesPerPage = 16384, SegmentAddress = "B800:0000",
                MemoryLayout = "2-Bank Interleaved CGA (2 bits/pixel)", RequiredAdapter = "CGA / EGA / VGA"
            },
            [2] = new ScreenModeSpec
            {
                Mode = 2, IsGraphics = true, ModeLabel = "CGA High-Res 2-Color Graphics",
                PixelWidth = 640, PixelHeight = 200, TextColumns = 80, TextRows = 25, CharCellSize = "8×8 px",
                BitDepthBpp = 1, SimultaneousColors = 2, PaletteColors = 16, SupportedPages = 1,
                BytesPerPage = 16384, SegmentAddress = "B800:0000",
                MemoryLayout = "2-Bank Interleaved CGA (1 bit/pixel)", RequiredAdapter = "CGA / EGA / VGA"
            },
            [3] = new ScreenModeSpec
            {
                Mode = 3, IsGraphics = true, ModeLabel = "Hercules Monochrome Graphics",
                PixelWidth = 720, PixelHeight = 348, TextColumns = 80, TextRows = 25, CharCellSize = "9×14 px",
                BitDepthBpp = 1, SimultaneousColors = 2, PaletteColors = 2, SupportedPages = 2,
                BytesPerPage = 32768, SegmentAddress = "B000:0000",
                MemoryLayout = "4-Bank Interleaved Monochrome (1 bpp)", RequiredAdapter = "Hercules"
            },
            [4] = new ScreenModeSpec
            {
                Mode = 4, IsGraphics = true, ModeLabel = "Olivetti / AT&T 640×400 Monochrome",
                PixelWidth = 640, PixelHeight = 400, TextColumns = 80, TextRows = 25, CharCellSize = "8×16 px",
                BitDepthBpp = 1, SimultaneousColors = 2, PaletteColors = 16, SupportedPages = 1,
                BytesPerPage = 32768, SegmentAddress = "B800:0000",
                MemoryLayout = "4-Bank Interleaved (1 bpp)", RequiredAdapter = "Olivetti"
            },
            [7] = new ScreenModeSpec
            {
                Mode = 7, IsGraphics = true, ModeLabel = "EGA/VGA 320×200 16-Color Graphics",
                PixelWidth = 320, PixelHeight = 200, TextColumns = 40, TextRows = 25, CharCellSize = "8×8 px",
                BitDepthBpp = 4, SimultaneousColors = 16, PaletteColors = 16, SupportedPages = 8,
                BytesPerPage = 32000, SegmentAddress = "A000:0000",
                MemoryLayout = "4-Plane Planar EGA/VGA (8 KB/plane)", RequiredAdapter = "EGA / VGA"
            },
            [8] = new ScreenModeSpec
            {
                Mode = 8, IsGraphics = true, ModeLabel = "EGA/VGA 640×200 16-Color Graphics",
                PixelWidth = 640, PixelHeight = 200, TextColumns = 80, TextRows = 25, CharCellSize = "8×8 px",
                BitDepthBpp = 4, SimultaneousColors = 16, PaletteColors = 16, SupportedPages = 4,
                BytesPerPage = 64000, SegmentAddress = "A000:0000",
                MemoryLayout = "4-Plane Planar EGA/VGA (16 KB/plane)", RequiredAdapter = "EGA / VGA"
            },
            [9] = new ScreenModeSpec
            {
                Mode = 9, IsGraphics = true, ModeLabel = "EGA/VGA 640×350 16-Color Graphics",
                PixelWidth = 640, PixelHeight = 350, TextColumns = 80, TextRows = 25, CharCellSize = "8×14 px",
                BitDepthBpp = 4, SimultaneousColors = 16, PaletteColors = 64, SupportedPages = 2,
                BytesPerPage = 112000, SegmentAddress = "A000:0000",
                MemoryLayout = "4-Plane Planar EGA/VGA (28 KB/plane)", RequiredAdapter = "EGA (128K+) / VGA"
            },
            [10] = new ScreenModeSpec
            {
                Mode = 10, IsGraphics = true, ModeLabel = "EGA/VGA 640×350 Monochrome (4 Shades)",
                PixelWidth = 640, PixelHeight = 350, TextColumns = 80, TextRows = 25, CharCellSize = "8×14 px",
                BitDepthBpp = 2, SimultaneousColors = 4, PaletteColors = 9, SupportedPages = 2,
                BytesPerPage = 56000, SegmentAddress = "A000:0000",
                MemoryLayout = "2-Plane Planar Monochrome", RequiredAdapter = "EGA / VGA (Mono)"
            },
            [11] = new ScreenModeSpec
            {
                Mode = 11, IsGraphics = true, ModeLabel = "VGA/MCGA 640×480 2-Color Graphics",
                PixelWidth = 640, PixelHeight = 480, TextColumns = 80, TextRows = 30, CharCellSize = "8×16 px",
                BitDepthBpp = 1, SimultaneousColors = 2, PaletteColors = 262144, SupportedPages = 1,
                BytesPerPage = 38400, SegmentAddress = "A000:0000",
                MemoryLayout = "1-Plane Linear Monochrome (1 bpp, 18-bit DAC)", RequiredAdapter = "VGA / MCGA"
            },
            [12] = new ScreenModeSpec
            {
                Mode = 12, IsGraphics = true, ModeLabel = "VGA High-Res 640×480 16-Color (Mode 12h)",
                PixelWidth = 640, PixelHeight = 480, TextColumns = 80, TextRows = 30, CharCellSize = "8×16 px",
                BitDepthBpp = 4, SimultaneousColors = 16, PaletteColors = 262144, SupportedPages = 1,
                BytesPerPage = 153600, SegmentAddress = "A000:0000",
                MemoryLayout = "4-Plane Planar VGA (38.4 KB/plane, 18-bit DAC)", RequiredAdapter = "VGA"
            },
            [13] = new ScreenModeSpec
            {
                Mode = 13, IsGraphics = true, ModeLabel = "VGA/MCGA 320×200 256-Color (Mode 13h)",
                PixelWidth = 320, PixelHeight = 200, TextColumns = 40, TextRows = 25, CharCellSize = "8×8 px",
                BitDepthBpp = 8, SimultaneousColors = 256, PaletteColors = 262144, SupportedPages = 1,
                BytesPerPage = 64000, SegmentAddress = "A000:0000",
                MemoryLayout = "Linear 8-bit Packed-Pixel (1 B/pixel, 18-bit DAC)", RequiredAdapter = "VGA / MCGA"
            }
        };
    }

    /// <summary>
    /// Full virtual QBasic text + graphics screen buffer supporting Modes 0-13,
    /// 16/256-color attributes + blink bit (colors 16..31), 14-column print zones, scrolling,
    /// multiple video pages, and video memory telemetry.
    /// </summary>
    public class VirtualScreenBuffer
    {
        private readonly object _lock = new object();
        private ScreenCell[,] _cells;

        public int ScreenModeNumber { get; private set; } = 0;
        public ScreenModeSpec ModeSpec => ScreenModeSpec.Get(ScreenModeNumber);
        public int Columns { get; private set; } = 80;
        public int Rows { get; private set; } = 25;
        public int PixelWidth { get; private set; } = 720;
        public int PixelHeight { get; private set; } = 400;
        public bool IsGraphicsMode => ModeSpec.IsGraphics;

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
        public int TotalPages { get; private set; } = 4;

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
                var spec = ScreenModeSpec.Get(mode);
                ScreenModeNumber = spec.Mode;
                Columns = spec.TextColumns;
                Rows = spec.TextRows;
                PixelWidth = spec.PixelWidth;
                PixelHeight = spec.PixelHeight;
                TotalPages = spec.SupportedPages;
                ActivePage = Math.Clamp(activePage, 0, Math.Max(0, TotalPages - 1));
                VisualPage = Math.Clamp(visualPage, 0, Math.Max(0, TotalPages - 1));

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
                    if (ScreenModeNumber == 0 && fg >= 16 && fg <= 31)
                    {
                        CurrentBlink = true;
                        CurrentForeground = fg - 16;
                    }
                    else if (ScreenModeNumber == 13)
                    {
                        CurrentBlink = false;
                        CurrentForeground = ((fg % 256) + 256) % 256;
                    }
                    else
                    {
                        CurrentBlink = false;
                        CurrentForeground = ((fg % 16) + 16) % 16;
                    }
                }
                if (background.HasValue && background.Value >= 0)
                {
                    CurrentBackground = ScreenModeNumber == 13 ? background.Value % 256 : background.Value % 8;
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

        public List<GraphicsDrawCommand> SnapshotGraphicsCommands()
        {
            lock (_lock) return new List<GraphicsDrawCommand>(GraphicsCommands);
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

        public int CalculateBytesPerPage()
        {
            if (ScreenModeNumber == 0) return Columns * Rows * 2;
            return ModeSpec.BytesPerPage;
        }

        public int CalculateVideoMemoryBytes()
        {
            return CalculateBytesPerPage() * Math.Max(1, TotalPages);
        }
    }
}
