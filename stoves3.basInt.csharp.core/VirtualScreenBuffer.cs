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
        public string Kind { get; init; } // PSET, PRESET, LINE, CIRCLE, PAINT, PUT
        public double X1 { get; init; }
        public double Y1 { get; init; }
        public double X2 { get; init; }
        public double Y2 { get; init; }
        public double Radius { get; init; }
        public int ColorIndex { get; init; }
        public bool Filled { get; init; }
        public bool IsBox { get; init; }
    }

    public enum PutAction
    {
        Xor,
        Pset,
        Preset,
        And,
        Or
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
    /// Full virtual QBasic text + pixel graphics framebuffer supporting Modes 0-13,
    /// authentic VGA 256-color palette, PSET/PRESET/LINE/CIRCLE/PAINT/POINT,
    /// QBasic binary GET/PUT sprite blitting, and BSAVE/BLOAD video memory transfers.
    /// </summary>
    public class VirtualScreenBuffer
    {
        private readonly object _lock = new object();
        private ScreenCell[,] _cells;
        private byte[] _pixels; // Indexed palette byte per pixel (PixelWidth * PixelHeight)
        private int _graphicsOpsCount;
        private readonly Palette _vga256 = new Palette(ColorAttributes.TwoFiftySix, ColorDepth.d8Bit);
        private byte[] _paletteRgb; // 256 * 3 RGB bytes (mutable via PALETTE)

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
        /// <summary>
        /// QBasic hides the text cursor by default during program execution unless explicitly
        /// enabled with LOCATE ,,1 (or temporarily displayed while waiting on INPUT).
        /// </summary>
        public bool CursorVisible { get; private set; } = false;
        private bool _pendingWrap = false;

        public int CharCellPixelWidth => Columns > 0 ? Math.Max(1, PixelWidth / Columns) : 8;
        public int CharCellPixelHeight => Rows > 0 ? Math.Max(1, PixelHeight / Rows) : 8;

        public int CurrentForeground { get; private set; } = 7;
        public int CurrentBackground { get; private set; } = 0;
        public bool CurrentBlink { get; private set; } = false;

        /// <summary>Last graphics cursor X/Y (for relative STEP coordinates).</summary>
        public int LastGfxX { get; private set; }
        public int LastGfxY { get; private set; }

        public int ActivePage { get; private set; } = 0;
        public int VisualPage { get; private set; } = 0;
        public int TotalPages { get; private set; } = 4;

        public int ViewPrintTop { get; private set; } = 1;
        public int ViewPrintBottom { get; private set; } = 25;

        public long Version { get; private set; }
        public long PixelVersion { get; private set; }
        public int GraphicsOperationsCount { get { lock (_lock) return _graphicsOpsCount; } }
        public List<GraphicsDrawCommand> GraphicsCommands { get; } = new List<GraphicsDrawCommand>();

        public event Action Changed;

        public VirtualScreenBuffer(int columns = 80, int rows = 25)
        {
            Columns = columns;
            Rows = rows;
            ViewPrintBottom = rows;
            _cells = new ScreenCell[rows, columns];
            _pixels = Array.Empty<byte>();
            InitDefaultPalette();
            ClearInternal();
        }

        private void InitDefaultPalette()
        {
            _paletteRgb = new byte[256 * 3];
            for (int i = 0; i < 256; i++)
            {
                var c = i < _vga256.ColorValues.Count ? _vga256.ColorValues[i] : System.Drawing.Color.Black;
                _paletteRgb[i * 3] = c.R;
                _paletteRgb[i * 3 + 1] = c.G;
                _paletteRgb[i * 3 + 2] = c.B;
            }

            // Authentic 2-color graphics modes (SCREEN 2, 3, 4, 11): color 1 = bright white
            if (ModeSpec.IsGraphics && ModeSpec.SimultaneousColors == 2)
            {
                _paletteRgb[1 * 3] = 255;
                _paletteRgb[1 * 3 + 1] = 255;
                _paletteRgb[1 * 3 + 2] = 255;
            }
            // Authentic CGA 4-color Palette 1 (SCREEN 1): 0=Black, 1=Cyan, 2=Magenta, 3=White
            else if (ScreenModeNumber == 1)
            {
                _paletteRgb[1 * 3] = 85;  _paletteRgb[1 * 3 + 1] = 255; _paletteRgb[1 * 3 + 2] = 255;
                _paletteRgb[2 * 3] = 255; _paletteRgb[2 * 3 + 1] = 85;  _paletteRgb[2 * 3 + 2] = 255;
                _paletteRgb[3 * 3] = 255; _paletteRgb[3 * 3 + 1] = 255; _paletteRgb[3 * 3 + 2] = 255;
            }
        }

        public (byte R, byte G, byte B) GetPaletteColor(int index)
        {
            int idx = ((index % 256) + 256) % 256;
            return (_paletteRgb[idx * 3], _paletteRgb[idx * 3 + 1], _paletteRgb[idx * 3 + 2]);
        }

        public string GetPaletteHex(int index)
        {
            var (r, g, b) = GetPaletteColor(index);
            return $"#{r:X2}{g:X2}{b:X2}";
        }

        public void SetPaletteColor(int index, byte r, byte g, byte b)
        {
            int idx = ((index % 256) + 256) % 256;
            lock (_lock)
            {
                _paletteRgb[idx * 3] = r;
                _paletteRgb[idx * 3 + 1] = g;
                _paletteRgb[idx * 3 + 2] = b;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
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

                // Authentic QBasic defaults on SCREEN switch:
                // cursor hidden, default foreground white (15 / max color in graphics, 7 in SCREEN 0)
                CursorVisible = false;
                _pendingWrap = false;
                CurrentBlink = false;
                CurrentBackground = 0;
                CurrentForeground = spec.IsGraphics
                    ? (spec.SimultaneousColors >= 16 ? 15 : Math.Max(1, spec.SimultaneousColors - 1))
                    : 7;

                ViewPrintTop = 1;
                ViewPrintBottom = Rows;
                _cells = new ScreenCell[Rows, Columns];
                _pixels = spec.IsGraphics ? new byte[PixelWidth * PixelHeight] : Array.Empty<byte>();
                _graphicsOpsCount = 0;
                LastGfxX = PixelWidth / 2;
                LastGfxY = PixelHeight / 2;
                InitDefaultPalette();
                GraphicsCommands.Clear();
                ClearInternal();
                PixelVersion++;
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
                if (IsGraphicsMode && _pixels.Length > 0)
                {
                    Array.Clear(_pixels, 0, _pixels.Length);
                    PixelVersion++;
                }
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
                _pendingWrap = false;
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
                if (row.HasValue || col.HasValue)
                    _pendingWrap = false;
                if (cursorVisible.HasValue)
                    CursorVisible = cursorVisible.Value;
                Version++;
            }
            Changed?.Invoke();
        }

        public void Cls(int mode = 0)
        {
            lock (_lock)
            {
                if (mode == 0 || mode == 2)
                {
                    ClearInternal();
                }
                if ((mode == 0 || mode == 1) && _pixels.Length > 0)
                {
                    Array.Clear(_pixels, 0, _pixels.Length);
                    _graphicsOpsCount = 0;
                    GraphicsCommands.Clear();
                    PixelVersion++;
                }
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
            _pendingWrap = false;
        }

        #region Pixel Graphics Primitives (PSET, PRESET, LINE, CIRCLE, PAINT, POINT, GET, PUT)

        private void EnsurePixelBuffer()
        {
            if (_pixels.Length != PixelWidth * PixelHeight)
            {
                _pixels = new byte[PixelWidth * PixelHeight];
            }
        }

        private void SetPixelUnsafe(int x, int y, byte color)
        {
            if ((uint)x < (uint)PixelWidth && (uint)y < (uint)PixelHeight)
            {
                _pixels[y * PixelWidth + x] = color;
            }
        }

        public int GetPixelColor(int x, int y)
        {
            lock (_lock)
            {
                if (_pixels.Length == 0 || (uint)x >= (uint)PixelWidth || (uint)y >= (uint)PixelHeight)
                    return -1;
                return _pixels[y * PixelWidth + x];
            }
        }

        public void DrawPset(int x, int y, int colorIndex)
        {
            lock (_lock)
            {
                EnsurePixelBuffer();
                SetPixelUnsafe(x, y, (byte)(colorIndex & 0xFF));
                LastGfxX = x;
                LastGfxY = y;
                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        public void DrawLine(int x1, int y1, int x2, int y2, int colorIndex, bool isBox = false, bool filled = false)
        {
            byte col = (byte)(colorIndex & 0xFF);
            lock (_lock)
            {
                EnsurePixelBuffer();
                if (isBox)
                {
                    int minX = Math.Min(x1, x2);
                    int maxX = Math.Max(x1, x2);
                    int minY = Math.Min(y1, y2);
                    int maxY = Math.Max(y1, y2);

                    if (filled)
                    {
                        int cMinX = Math.Clamp(minX, 0, PixelWidth - 1);
                        int cMaxX = Math.Clamp(maxX, 0, PixelWidth - 1);
                        int cMinY = Math.Clamp(minY, 0, PixelHeight - 1);
                        int cMaxY = Math.Clamp(maxY, 0, PixelHeight - 1);
                        if (minX < PixelWidth && maxX >= 0 && minY < PixelHeight && maxY >= 0)
                        {
                            for (int y = cMinY; y <= cMaxY; y++)
                            {
                                int rowOff = y * PixelWidth;
                                for (int x = cMinX; x <= cMaxX; x++)
                                    _pixels[rowOff + x] = col;
                            }
                        }
                    }
                    else
                    {
                        for (int x = minX; x <= maxX; x++)
                        {
                            SetPixelUnsafe(x, minY, col);
                            SetPixelUnsafe(x, maxY, col);
                        }
                        for (int y = minY; y <= maxY; y++)
                        {
                            SetPixelUnsafe(minX, y, col);
                            SetPixelUnsafe(maxX, y, col);
                        }
                    }
                }
                else
                {
                    // Bresenham line algorithm
                    int dx = Math.Abs(x2 - x1);
                    int sx = x1 < x2 ? 1 : -1;
                    int dy = -Math.Abs(y2 - y1);
                    int sy = y1 < y2 ? 1 : -1;
                    int err = dx + dy;
                    int cx = x1, cy = y1;

                    while (true)
                    {
                        SetPixelUnsafe(cx, cy, col);
                        if (cx == x2 && cy == y2) break;
                        int e2 = 2 * err;
                        if (e2 >= dy) { err += dy; cx += sx; }
                        if (e2 <= dx) { err += dx; cy += sy; }
                    }
                }

                LastGfxX = x2;
                LastGfxY = y2;
                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        public void DrawCircle(int cx, int cy, int radius, int colorIndex)
        {
            byte col = (byte)(colorIndex & 0xFF);
            lock (_lock)
            {
                EnsurePixelBuffer();
                if (radius <= 0)
                {
                    SetPixelUnsafe(cx, cy, col);
                }
                else
                {
                    int x = radius;
                    int y = 0;
                    int err = 1 - x;
                    while (x >= y)
                    {
                        SetPixelUnsafe(cx + x, cy + y, col);
                        SetPixelUnsafe(cx + y, cy + x, col);
                        SetPixelUnsafe(cx - y, cy + x, col);
                        SetPixelUnsafe(cx - x, cy + y, col);
                        SetPixelUnsafe(cx - x, cy - y, col);
                        SetPixelUnsafe(cx - y, cy - x, col);
                        SetPixelUnsafe(cx + y, cy - x, col);
                        SetPixelUnsafe(cx + x, cy - y, col);
                        y++;
                        if (err < 0)
                        {
                            err += 2 * y + 1;
                        }
                        else
                        {
                            x--;
                            err += 2 * (y - x) + 1;
                        }
                    }
                }

                LastGfxX = cx;
                LastGfxY = cy;
                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        public void DrawPaint(int startX, int startY, int fillColorIndex, int? borderColorIndex = null)
        {
            byte fill = (byte)(fillColorIndex & 0xFF);
            lock (_lock)
            {
                EnsurePixelBuffer();
                if ((uint)startX >= (uint)PixelWidth || (uint)startY >= (uint)PixelHeight) return;

                byte targetColor = _pixels[startY * PixelWidth + startX];
                if (borderColorIndex.HasValue)
                {
                    byte border = (byte)(borderColorIndex.Value & 0xFF);
                    if (targetColor == border || targetColor == fill) return;
                    ScanlineFloodFill(startX, startY, fill, p => p != border && p != fill);
                }
                else
                {
                    if (targetColor == fill) return;
                    ScanlineFloodFill(startX, startY, fill, p => p == targetColor);
                }

                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        private void ScanlineFloodFill(int sx, int sy, byte fill, Func<byte, bool> canFill)
        {
            var stack = new Stack<(int X, int Y)>();
            stack.Push((sx, sy));
            int safety = PixelWidth * PixelHeight;

            while (stack.Count > 0 && safety-- > 0)
            {
                var (x, y) = stack.Pop();
                if ((uint)y >= (uint)PixelHeight) continue;

                int row = y * PixelWidth;
                int lx = x;
                while (lx >= 0 && canFill(_pixels[row + lx])) lx--;
                lx++;

                int rx = x;
                while (rx < PixelWidth && canFill(_pixels[row + rx])) rx++;
                rx--;

                if (lx > rx) continue;

                bool spanAbove = false, spanBelow = false;
                for (int px = lx; px <= rx; px++)
                {
                    _pixels[row + px] = fill;

                    if (y > 0)
                    {
                        bool aboveOk = canFill(_pixels[(y - 1) * PixelWidth + px]);
                        if (!spanAbove && aboveOk) { stack.Push((px, y - 1)); spanAbove = true; }
                        else if (spanAbove && !aboveOk) spanAbove = false;
                    }
                    if (y < PixelHeight - 1)
                    {
                        bool belowOk = canFill(_pixels[(y + 1) * PixelWidth + px]);
                        if (!spanBelow && belowOk) { stack.Push((px, y + 1)); spanBelow = true; }
                        else if (spanBelow && !belowOk) spanBelow = false;
                    }
                }
            }
        }

        /// <summary>
        /// Authentic QBasic GET (x1, y1)-(x2, y2), array binary sprite capture.
        /// In SCREEN 13 (8bpp): 2-byte LE widthInBits (w*8), 2-byte LE height (h), followed by w*h raw palette bytes.
        /// </summary>
        public byte[] CaptureSpriteBytes(int x1, int y1, int x2, int y2)
        {
            lock (_lock)
            {
                EnsurePixelBuffer();
                int minX = Math.Clamp(Math.Min(x1, x2), 0, PixelWidth - 1);
                int maxX = Math.Clamp(Math.Max(x1, x2), 0, PixelWidth - 1);
                int minY = Math.Clamp(Math.Min(y1, y2), 0, PixelHeight - 1);
                int maxY = Math.Clamp(Math.Max(y1, y2), 0, PixelHeight - 1);

                int w = maxX - minX + 1;
                int h = maxY - minY + 1;
                int bpp = Math.Max(1, ModeSpec.BitDepthBpp);
                int widthHeader = ScreenModeNumber == 13 ? w * 8 : w;

                byte[] buf = new byte[4 + w * h];
                buf[0] = (byte)(widthHeader & 0xFF);
                buf[1] = (byte)((widthHeader >> 8) & 0xFF);
                buf[2] = (byte)(h & 0xFF);
                buf[3] = (byte)((h >> 8) & 0xFF);

                int dst = 4;
                for (int y = minY; y <= maxY; y++)
                {
                    int rowOff = y * PixelWidth;
                    for (int x = minX; x <= maxX; x++)
                    {
                        buf[dst++] = _pixels[rowOff + x];
                    }
                }
                return buf;
            }
        }

        /// <summary>
        /// Authentic QBasic PUT (x, y), array [, PSET|PRESET|XOR|OR|AND] sprite blitting.
        /// Compatible with both runtime GET buffers and genuine DOS BSAVE'd .SQR/.PIC sprite files!
        /// </summary>
        public void BlitSpriteBytes(int dstX, int dstY, byte[] spriteBytes, PutAction action)
        {
            if (spriteBytes == null || spriteBytes.Length < 4) return;

            lock (_lock)
            {
                EnsurePixelBuffer();
                int rawW = spriteBytes[0] | (spriteBytes[1] << 8);
                int h = spriteBytes[2] | (spriteBytes[3] << 8);
                if (rawW <= 0 || h <= 0) return;

                // In SCREEN 13, QBasic stores width in bits (w * 8). Handle both w*8 and plain w gracefully.
                int w = (ScreenModeNumber == 13 && rawW >= 8 && (rawW % 8 == 0)) ? rawW / 8 : rawW;
                if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;

                int src = 4;
                for (int y = 0; y < h; y++)
                {
                    int py = dstY + y;
                    if ((uint)py >= (uint)PixelHeight)
                    {
                        src += w;
                        continue;
                    }
                    int rowOff = py * PixelWidth;
                    for (int x = 0; x < w; x++)
                    {
                        if (src >= spriteBytes.Length) break;
                        byte sp = spriteBytes[src++];
                        int px = dstX + x;
                        if ((uint)px >= (uint)PixelWidth) continue;

                        int idx = rowOff + px;
                        _pixels[idx] = action switch
                        {
                            PutAction.Pset => sp,
                            PutAction.Preset => (byte)(~sp),
                            PutAction.Xor => (byte)(_pixels[idx] ^ sp),
                            PutAction.Or => (byte)(_pixels[idx] | sp),
                            PutAction.And => (byte)(_pixels[idx] & sp),
                            _ => (byte)(_pixels[idx] ^ sp)
                        };
                    }
                }

                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        /// <summary>Reads raw pixel bytes from VGA framebuffer (for DEF SEG = &amp;HA000 + BSAVE).</summary>
        public byte[] ReadVideoMemory(int offset, int length)
        {
            lock (_lock)
            {
                EnsurePixelBuffer();
                int len = Math.Clamp(length, 0, Math.Max(0, _pixels.Length - Math.Max(0, offset)));
                byte[] res = new byte[len];
                if (len > 0 && offset >= 0) Array.Copy(_pixels, offset, res, 0, len);
                return res;
            }
        }

        /// <summary>Writes raw pixel bytes into VGA framebuffer (for DEF SEG = &amp;HA000 + BLOAD / POKE).</summary>
        public void WriteVideoMemory(int offset, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            lock (_lock)
            {
                EnsurePixelBuffer();
                if (offset < 0 || offset >= _pixels.Length) return;
                int len = Math.Min(data.Length, _pixels.Length - offset);
                Array.Copy(data, 0, _pixels, offset, len);
                _graphicsOpsCount++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        /// <summary>
        /// Renders the current indexed pixel buffer to an RGBA byte array (4 bytes/pixel)
        /// using the active VGA 256-color palette (or monochrome phosphor palette if MDA/Hercules).
        /// </summary>
        public byte[] SnapshotRgbaPixels(SystemConfig config)
        {
            lock (_lock)
            {
                if (!IsGraphicsMode || _pixels.Length == 0) return Array.Empty<byte>();
                byte[] rgba = new byte[_pixels.Length * 4];
                var mon = config?.ActiveMonitor;
                bool isGreen = mon?.Id == MonitorProfileId.HerculesGreen;
                bool isAmber = mon?.Id == MonitorProfileId.MdaAmber;

                for (int i = 0; i < _pixels.Length; i++)
                {
                    byte idx = _pixels[i];
                    int dst = i * 4;
                    if (idx == 0)
                    {
                        rgba[dst] = 0; rgba[dst + 1] = 0; rgba[dst + 2] = 0; rgba[dst + 3] = 0;
                        continue;
                    }

                    byte r = _paletteRgb[idx * 3];
                    byte g = _paletteRgb[idx * 3 + 1];
                    byte b = _paletteRgb[idx * 3 + 2];

                    if (isGreen)
                    {
                        int lum = (r * 30 + g * 59 + b * 11) / 100;
                        rgba[dst] = (byte)(lum / 4);
                        rgba[dst + 1] = (byte)Math.Min(255, Math.Max(80, lum));
                        rgba[dst + 2] = (byte)(lum / 3);
                    }
                    else if (isAmber)
                    {
                        int lum = (r * 30 + g * 59 + b * 11) / 100;
                        rgba[dst] = (byte)Math.Min(255, Math.Max(90, lum));
                        rgba[dst + 1] = (byte)(lum * 0.68);
                        rgba[dst + 2] = (byte)(lum * 0.08);
                    }
                    else
                    {
                        rgba[dst] = r;
                        rgba[dst + 1] = g;
                        rgba[dst + 2] = b;
                    }
                    rgba[dst + 3] = 255;
                }
                return rgba;
            }
        }

        #endregion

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
                        if (rawCh == '\0') continue;
                        char ch = (rawCh >= 1 && rawCh <= 31 && rawCh != '\r' && rawCh != '\n' && rawCh != '\b' && rawCh != '\t')
                            ? Cp437.ByteToUnicode((byte)rawCh)
                            : rawCh;
                        if (ch == '\r')
                        {
                            CursorCol = 1;
                            _pendingWrap = false;
                        }
                        else if (ch == '\n')
                        {
                            NewLineInternal();
                        }
                        else if (ch == '\t')
                        {
                            int spaces = 8 - ((CursorCol - 1) % 8);
                            for (int s = 0; s < spaces; s++) WriteCharInternal(' ');
                        }
                        else if (ch == '\b')
                        {
                            if (_pendingWrap)
                            {
                                _pendingWrap = false;
                                _cells[CursorRow - 1, CursorCol - 1] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                                RasterizeCharToPixelsInternal(CursorRow - 1, CursorCol - 1, ' ', CurrentForeground);
                            }
                            else if (CursorCol > 1)
                            {
                                CursorCol--;
                                _cells[CursorRow - 1, CursorCol - 1] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                                RasterizeCharToPixelsInternal(CursorRow - 1, CursorCol - 1, ' ', CurrentForeground);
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
            if (_pendingWrap)
            {
                NewLineInternal();
            }

            if (CursorRow < 1) CursorRow = 1;
            if (CursorRow > Rows) CursorRow = Rows;
            if (CursorCol < 1) CursorCol = 1;
            if (CursorCol > Columns)
            {
                NewLineInternal();
            }

            int r0 = CursorRow - 1;
            int c0 = CursorCol - 1;
            _cells[r0, c0] = new ScreenCell
            {
                Character = ch,
                Foreground = CurrentForeground,
                Background = CurrentBackground,
                Blink = CurrentBlink
            };

            RasterizeCharToPixelsInternal(r0, c0, ch, CurrentForeground);

            if (CursorCol < Columns)
            {
                CursorCol++;
            }
            else
            {
                _pendingWrap = true;
            }
        }

        private void RasterizeCharToPixelsInternal(int row0, int col0, char ch, int fgColor)
        {
            if (!IsGraphicsMode) return;
            EnsurePixelBuffer();

            int cw = CharCellPixelWidth;
            int chH = CharCellPixelHeight;
            int x0 = col0 * cw;
            int y0 = row0 * chH;
            if (x0 >= PixelWidth || y0 >= PixelHeight) return;

            byte[] glyph = VgaBitmapFont.GetGlyph8x8(ch);
            byte fg = ModeSpec.SimultaneousColors == 2
                ? (byte)(fgColor == 0 ? 0 : 1)
                : (byte)(fgColor & 0xFF);

            for (int py = 0; py < chH; py++)
            {
                int dstY = y0 + py;
                if ((uint)dstY >= (uint)PixelHeight) break;
                int srcRow = chH == 8 ? py : (py * 8) / chH;
                byte rowBits = glyph[srcRow];
                int rowOff = dstY * PixelWidth;

                for (int px = 0; px < cw; px++)
                {
                    int dstX = x0 + px;
                    if ((uint)dstX >= (uint)PixelWidth) break;
                    int srcCol = cw == 8 ? px : (px * 8) / cw;
                    bool on = srcCol < 8 && (rowBits & (0x80 >> srcCol)) != 0;
                    _pixels[rowOff + dstX] = on ? fg : (byte)0;
                }
            }
            PixelVersion++;
        }

        private void ScrollGraphicsPixelsUpInternal(int topRow0, int botRow0)
        {
            if (!IsGraphicsMode || _pixels.Length == 0) return;
            int chH = CharCellPixelHeight;
            int topY = topRow0 * chH;
            int botEndY = Math.Min(PixelHeight, (botRow0 + 1) * chH);
            int shiftBytes = chH * PixelWidth;
            int regionStart = topY * PixelWidth;
            int regionEnd = botEndY * PixelWidth;
            int copyLen = regionEnd - regionStart - shiftBytes;
            if (copyLen > 0)
            {
                Array.Copy(_pixels, regionStart + shiftBytes, _pixels, regionStart, copyLen);
                Array.Clear(_pixels, regionEnd - shiftBytes, shiftBytes);
            }
            else if (regionEnd > regionStart)
            {
                Array.Clear(_pixels, regionStart, regionEnd - regionStart);
            }
            PixelVersion++;
        }

        private void NewLineInternal()
        {
            _pendingWrap = false;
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
                ScrollGraphicsPixelsUpInternal(topIdx, botIdx);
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
