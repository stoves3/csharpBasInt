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
        private ScreenCell[][,] _pageCells;
        private byte[][] _pagePixels; // Indexed palette byte per pixel per page (PixelWidth * PixelHeight)
        private bool[] _pageDirty;
        private int _graphicsOpsCount;
        private long _pageCopyCount;
        private long _pageSwitchCount;
        private string _lastPcopySummary = "None yet";
        private readonly Palette _vga256 = new Palette(ColorAttributes.TwoFiftySix, ColorDepth.d8Bit);
        private byte[] _paletteRgb; // 256 * 3 RGB bytes (mutable via PALETTE)

        private ScreenCell[,] ActiveCells => _pageCells[ActivePage];
        private ScreenCell[,] VisualCells => _pageCells[VisualPage];
        private byte[] ActivePixels => _pagePixels[ActivePage];
        private byte[] VisualPixels => _pagePixels[VisualPage];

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
        public int LastGfxColor { get; private set; } = -1;

        public void SetLastGfxCursor(int x, int y)
        {
            lock (_lock)
            {
                LastGfxX = x;
                LastGfxY = y;
            }
        }

        public int ActivePage { get; private set; } = 0;
        public int VisualPage { get; private set; } = 0;
        public int TotalPages { get; private set; } = 4;

        public long PageCopyCount { get { lock (_lock) return _pageCopyCount; } }
        public long PageSwitchCount { get { lock (_lock) return _pageSwitchCount; } }
        public string LastPcopySummary { get { lock (_lock) return _lastPcopySummary; } }

        public int ViewPrintTop { get; private set; } = 1;
        public int ViewPrintBottom { get; private set; } = 25;

        // Graphics clipping viewport (VIEW [SCREEN] (x1, y1)-(x2, y2))
        private bool _gfxClipActive;
        private int _gfxClipMinX;
        private int _gfxClipMinY;
        private int _gfxClipMaxX;
        private int _gfxClipMaxY;
        private int _gfxOriginX;
        private int _gfxOriginY;

        // Logical coordinate window (WINDOW [SCREEN] (x1, y1)-(x2, y2))
        private bool _windowActive;
        private bool _windowIsScreen;
        private double _windowMinX;
        private double _windowMaxX;
        private double _windowMinY;
        private double _windowMaxY;
        private double _lastLogicalX;
        private double _lastLogicalY;
        private bool _hasLastLogical;

        public bool HasLogicalWindow
        {
            get { lock (_lock) return _windowActive; }
        }

        public long Version { get; private set; }
        public long PixelVersion { get; private set; }
        public long PaletteVersion { get; private set; }
        public long ResetVersion { get; private set; }
        public int GraphicsOperationsCount { get { lock (_lock) return _graphicsOpsCount; } }
        public List<GraphicsDrawCommand> GraphicsCommands { get; } = new List<GraphicsDrawCommand>();

        public event Action Changed;

        public VirtualScreenBuffer(int columns = 80, int rows = 25)
        {
            Columns = columns;
            Rows = rows;
            ViewPrintBottom = rows;
            TotalPages = ScreenModeSpec.Get(0).SupportedPages;
            InitDefaultPalette();
            AllocateAllPagesInternal(isGraphics: false);
        }

        private void AllocateAllPagesInternal(bool isGraphics)
        {
            int pages = Math.Max(1, TotalPages);
            _pageCells = new ScreenCell[pages][,];
            _pagePixels = new byte[pages][];
            _pageDirty = new bool[pages];
            for (int p = 0; p < pages; p++)
            {
                _pageCells[p] = new ScreenCell[Rows, Columns];
                _pagePixels[p] = isGraphics ? new byte[PixelWidth * PixelHeight] : Array.Empty<byte>();
                ClearPageCellsInternal(p);
            }
            CursorRow = ViewPrintTop;
            CursorCol = 1;
            _pendingWrap = false;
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

        /// <summary>
        /// Decodes an IBM EGA 6-bit palette color number (0..63, bit layout r'g'b'RGB) to 8-bit RGB.
        /// Primary bits (R=4, G=2, B=1) contribute 170; secondary bits (r'=32, g'=16, b'=8) contribute 85.
        /// </summary>
        public static (byte R, byte G, byte B) DecodeEga64Color(int colorIndex)
        {
            int c = colorIndex & 0x3F;
            byte r = (byte)(((c & 0x04) != 0 ? 170 : 0) + ((c & 0x20) != 0 ? 85 : 0));
            byte g = (byte)(((c & 0x02) != 0 ? 170 : 0) + ((c & 0x10) != 0 ? 85 : 0));
            byte b = (byte)(((c & 0x01) != 0 ? 170 : 0) + ((c & 0x08) != 0 ? 85 : 0));
            return (r, g, b);
        }

        /// <summary>
        /// Applies a QBasic <c>PALETTE attribute, color</c> statement using the encoding appropriate
        /// for the current screen mode: 6-bit EGA color (0..63) in SCREEN 0/9, 4-bit IRGB index (0..15)
        /// in SCREEN 1/2/7/8, and 18-bit packed VGA RGB (R + G*256 + B*65536) in SCREEN 11/12/13.
        /// </summary>
        public void SetQBasicPaletteEntry(int attribute, int colorValue)
        {
            byte r, g, b;
            switch (ScreenModeNumber)
            {
                case 0:
                case 9:
                    (r, g, b) = DecodeEga64Color(colorValue);
                    break;
                case 1:
                case 2:
                case 7:
                case 8:
                {
                    int idx = colorValue & 0x0F;
                    var c = idx < _vga256.ColorValues.Count ? _vga256.ColorValues[idx] : System.Drawing.Color.Black;
                    r = c.R; g = c.G; b = c.B;
                    break;
                }
                case 10:
                {
                    byte lum = (colorValue & 0x0F) switch
                    {
                        0 => 0,
                        4 => 255,
                        8 => 255,
                        _ => 170
                    };
                    r = lum; g = lum; b = lum;
                    break;
                }
                default:
                    // VGA 18-bit packed: R + G*256 + B*65536 (0..63 each)
                    r = (byte)Math.Min(255, (colorValue & 0x3F) * 4);
                    g = (byte)Math.Min(255, ((colorValue >> 8) & 0x3F) * 4);
                    b = (byte)Math.Min(255, ((colorValue >> 16) & 0x3F) * 4);
                    break;
            }
            SetPaletteColor(attribute, r, g, b);
        }

        public void SetPaletteColor(int index, byte r, byte g, byte b)
        {
            int idx = ((index % 256) + 256) % 256;
            lock (_lock)
            {
                int o = idx * 3;
                if (_paletteRgb[o] == r && _paletteRgb[o + 1] == g && _paletteRgb[o + 2] == b) return;
                _paletteRgb[o] = r;
                _paletteRgb[o + 1] = g;
                _paletteRgb[o + 2] = b;
                PaletteVersion++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        public void ResetDefaultPalette()
        {
            lock (_lock)
            {
                InitDefaultPalette();
                PaletteVersion++;
                PixelVersion++;
                Version++;
            }
            Changed?.Invoke();
        }

        /// <summary>Reads a byte from simulated B800:0000 text VRAM (even offset = CP437 char, odd = attribute).</summary>
        public byte ReadTextMemoryByte(int offset)
        {
            lock (_lock)
            {
                if (offset < 0 || Columns <= 0 || Rows <= 0) return 0;
                int cellIndex = offset / 2;
                int r = cellIndex / Columns;
                int c = cellIndex % Columns;
                if (r < 0 || r >= Rows || c < 0 || c >= Columns) return 0;
                var cell = ActiveCells[r, c];
                if ((offset & 1) == 0)
                    return (byte)Cp437.UnicodeToCp437Byte(cell.Character);
                return (byte)((cell.Blink ? 0x80 : 0) | ((cell.Background & 0x07) << 4) | (cell.Foreground & 0x0F));
            }
        }

        /// <summary>Writes a byte into simulated B800:0000 text VRAM (even offset = CP437 char, odd = attribute).</summary>
        public void WriteTextMemoryByte(int offset, byte value)
        {
            bool notify = false;
            lock (_lock)
            {
                if (offset < 0 || Columns <= 0 || Rows <= 0) return;
                int cellIndex = offset / 2;
                int r = cellIndex / Columns;
                int c = cellIndex % Columns;
                if (r < 0 || r >= Rows || c < 0 || c >= Columns) return;
                var cell = ActiveCells[r, c];
                if ((offset & 1) == 0)
                {
                    cell.Character = Cp437.ByteToUnicode(value);
                }
                else
                {
                    cell.Foreground = value & 0x0F;
                    cell.Background = (value >> 4) & 0x07;
                    cell.Blink = (value & 0x80) != 0;
                }
                ActiveCells[r, c] = cell;
                _pageDirty[ActivePage] = true;
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>Writes a block of bytes into simulated B800:0000 text VRAM with a single change notification.</summary>
        public void WriteTextMemoryBlock(int offset, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            bool notify = false;
            lock (_lock)
            {
                if (Columns <= 0 || Rows <= 0) return;
                int maxBytes = Rows * Columns * 2;
                int start = Math.Max(0, offset);
                if (start >= maxBytes) return;
                int count = Math.Min(data.Length, maxBytes - start);
                for (int i = 0; i < count; i++)
                {
                    int pos = start + i;
                    int cellIndex = pos / 2;
                    int r = cellIndex / Columns;
                    int c = cellIndex % Columns;
                    var cell = ActiveCells[r, c];
                    byte value = data[i];
                    if ((pos & 1) == 0)
                    {
                        cell.Character = Cp437.ByteToUnicode(value);
                    }
                    else
                    {
                        cell.Foreground = value & 0x0F;
                        cell.Background = (value >> 4) & 0x07;
                        cell.Blink = (value & 0x80) != 0;
                    }
                    ActiveCells[r, c] = cell;
                }
                _pageDirty[ActivePage] = true;
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        public void SetScreenMode(int mode, int colorSwitch = 0, int activePage = 0, int visualPage = 0, bool forceReset = false)
        {
            bool notify = false;
            lock (_lock)
            {
                var spec = ScreenModeSpec.Get(mode);

                // Authentic QBasic behavior: calling SCREEN with the SAME mode only switches
                // ActivePage (draw target) and VisualPage (CRT display) without erasing VRAM!
                if (!forceReset && spec.Mode == ScreenModeNumber && _pageCells != null && _pageCells.Length == spec.SupportedPages)
                {
                    int newActive = Math.Clamp(activePage, 0, Math.Max(0, TotalPages - 1));
                    int newVisual = Math.Clamp(visualPage, 0, Math.Max(0, TotalPages - 1));
                    bool visualChanged = newVisual != VisualPage;
                    bool activeChanged = newActive != ActivePage;
                    ActivePage = newActive;
                    VisualPage = newVisual;
                    if (activeChanged || visualChanged)
                    {
                        _pageSwitchCount++;
                        Version++;
                    }
                    if (visualChanged)
                    {
                        PixelVersion++;
                        notify = true;
                    }
                }
                else
                {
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
                    _gfxClipActive = false;
                    _gfxOriginX = 0;
                    _gfxOriginY = 0;
                    _windowActive = false;
                    _windowIsScreen = false;
                    _hasLastLogical = false;
                    _graphicsOpsCount = 0;
                    _pageCopyCount = 0;
                    _pageSwitchCount = 0;
                    _lastPcopySummary = "None yet";
                    LastGfxX = PixelWidth / 2;
                    LastGfxY = PixelHeight / 2;
                    LastGfxColor = -1;
                    InitDefaultPalette();
                    GraphicsCommands.Clear();
                    AllocateAllPagesInternal(spec.IsGraphics);
                    ResetVersion++;
                    PixelVersion++;
                    Version++;
                    notify = true;
                }
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>
        /// Authentic QBasic PCOPY sourcePage, destPage — copies the entire video memory page
        /// (both character cells and graphics pixel plane) from sourcePage to destPage for
        /// flicker-free double-buffered animation and instant screen transitions.
        /// </summary>
        public void CopyPage(int sourcePage, int destPage)
        {
            bool notify = false;
            lock (_lock)
            {
                int maxPage = Math.Max(0, TotalPages - 1);
                int src = Math.Clamp(sourcePage, 0, maxPage);
                int dst = Math.Clamp(destPage, 0, maxPage);

                if (src != dst)
                {
                    Array.Copy(_pageCells[src], _pageCells[dst], _pageCells[src].Length);
                    if (IsGraphicsMode && _pagePixels[src].Length > 0 && _pagePixels[dst].Length == _pagePixels[src].Length)
                    {
                        Array.Copy(_pagePixels[src], _pagePixels[dst], _pagePixels[src].Length);
                    }
                    _pageDirty[dst] = _pageDirty[src] || true;
                }

                _pageCopyCount++;
                _lastPcopySummary = $"PCOPY {src} → {dst} ({CalculateBytesPerPage() / 1024.0:F1} KB)";
                Version++;

                if (dst == VisualPage)
                {
                    PixelVersion++;
                    notify = true;
                }
            }
            if (notify) Changed?.Invoke();
        }

        public List<int> SnapshotPopulatedPages()
        {
            lock (_lock)
            {
                var list = new List<int>();
                for (int p = 0; p < _pageDirty.Length; p++)
                {
                    if (_pageDirty[p]) list.Add(p);
                }
                return list;
            }
        }

        public void SetWidth(int columns, int rows = 0)
        {
            lock (_lock)
            {
                if (columns == 40 || columns == 80) Columns = columns;
                if (rows == 25 || rows == 30 || rows == 43 || rows == 50 || rows == 60) Rows = rows;
                ViewPrintTop = 1;
                ViewPrintBottom = Rows;
                AllocateAllPagesInternal(IsGraphicsMode);
                if (IsGraphicsMode) PixelVersion++;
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
                    CurrentBackground = ScreenModeNumber == 13
                        ? ((background.Value % 256) + 256) % 256
                        : (ScreenModeNumber == 0
                            ? ((background.Value % 8) + 8) % 8
                            : ((background.Value % 16) + 16) % 16);
                }
                Version++;
            }
            if (ActivePage == VisualPage) Changed?.Invoke();
        }

        public void Locate(int? row, int? col, bool? cursorVisible = null)
        {
            bool notify;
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
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        public void Cls(int mode = 0)
        {
            bool notify;
            lock (_lock)
            {
                if (mode == 2)
                {
                    ClearPageCellsRangeInternal(ActivePage, ViewPrintTop - 1, ViewPrintBottom - 1);
                    if (IsGraphicsMode && ActivePixels.Length > 0 && Rows > 0)
                    {
                        int yStart = Math.Clamp((ViewPrintTop - 1) * PixelHeight / Rows, 0, PixelHeight);
                        int yEnd = Math.Clamp(ViewPrintBottom * PixelHeight / Rows, 0, PixelHeight);
                        if (yEnd > yStart)
                        {
                            Array.Clear(ActivePixels, yStart * PixelWidth, (yEnd - yStart) * PixelWidth);
                            if (ActivePage == VisualPage) PixelVersion++;
                        }
                    }
                    CursorRow = ViewPrintTop;
                    CursorCol = 1;
                    _pendingWrap = false;
                }
                else if (mode == 0)
                {
                    ClearPageCellsInternal(ActivePage);
                    CursorRow = ViewPrintTop;
                    CursorCol = 1;
                    _pendingWrap = false;
                }
                if ((mode == 0 || mode == 1) && ActivePixels.Length > 0)
                {
                    Array.Clear(ActivePixels, 0, ActivePixels.Length);
                    LastGfxX = PixelWidth / 2;
                    LastGfxY = PixelHeight / 2;
                    if (ActivePage == VisualPage)
                    {
                        _graphicsOpsCount = 0;
                        GraphicsCommands.Clear();
                        PixelVersion++;
                    }
                }
                if (mode == 0) _pageDirty[ActivePage] = false;
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        private void ClearPageCellsInternal(int page) =>
            ClearPageCellsRangeInternal(page, 0, Rows - 1);

        private void ClearPageCellsRangeInternal(int page, int topRowIdx, int bottomRowIdx)
        {
            var cells = _pageCells[page];
            int r0 = Math.Clamp(topRowIdx, 0, Math.Max(0, Rows - 1));
            int r1 = Math.Clamp(bottomRowIdx, r0, Math.Max(0, Rows - 1));
            for (int r = r0; r <= r1; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    cells[r, c] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                }
            }
        }

        #region Pixel Graphics Primitives (PSET, PRESET, LINE, CIRCLE, PAINT, POINT, GET, PUT)

        public void SetGraphicsViewport(int x1, int y1, int x2, int y2, bool screenCoords, int? fillColor = null, int? borderColor = null)
        {
            bool notify = false;
            lock (_lock)
            {
                EnsurePixelBuffer();
                int minX = Math.Clamp(Math.Min(x1, x2), 0, Math.Max(0, PixelWidth - 1));
                int maxX = Math.Clamp(Math.Max(x1, x2), 0, Math.Max(0, PixelWidth - 1));
                int minY = Math.Clamp(Math.Min(y1, y2), 0, Math.Max(0, PixelHeight - 1));
                int maxY = Math.Clamp(Math.Max(y1, y2), 0, Math.Max(0, PixelHeight - 1));

                _gfxClipActive = true;
                _gfxClipMinX = minX;
                _gfxClipMaxX = maxX;
                _gfxClipMinY = minY;
                _gfxClipMaxY = maxY;
                _gfxOriginX = screenCoords ? 0 : minX;
                _gfxOriginY = screenCoords ? 0 : minY;

                if (fillColor.HasValue)
                {
                    byte col = (byte)(fillColor.Value & 0xFF);
                    var pixels = ActivePixels;
                    for (int y = minY; y <= maxY; y++)
                    {
                        int rowOff = y * PixelWidth;
                        for (int x = minX; x <= maxX; x++) pixels[rowOff + x] = col;
                    }
                    _pageDirty[ActivePage] = true;
                    notify = ActivePage == VisualPage;
                }
                if (borderColor.HasValue)
                {
                    byte bcol = (byte)(borderColor.Value & 0xFF);
                    var pixels = ActivePixels;
                    int bx1 = Math.Max(0, minX - 1), bx2 = Math.Min(PixelWidth - 1, maxX + 1);
                    int by1 = Math.Max(0, minY - 1), by2 = Math.Min(PixelHeight - 1, maxY + 1);
                    for (int x = bx1; x <= bx2; x++) { pixels[by1 * PixelWidth + x] = bcol; pixels[by2 * PixelWidth + x] = bcol; }
                    for (int y = by1; y <= by2; y++) { pixels[y * PixelWidth + bx1] = bcol; pixels[y * PixelWidth + bx2] = bcol; }
                    _pageDirty[ActivePage] = true;
                    notify = ActivePage == VisualPage;
                }
                if (notify) { PixelVersion++; Version++; }
            }
            if (notify) Changed?.Invoke();
        }

        public void ResetGraphicsViewport()
        {
            lock (_lock)
            {
                _gfxClipActive = false;
                _gfxOriginX = 0;
                _gfxOriginY = 0;
            }
        }

        /// <summary>
        /// Authentic QBasic WINDOW [SCREEN] (x1, y1)-(x2, y2).
        /// When screenCoords is false (Cartesian), Y increases upward; when true, Y increases downward.
        /// Coordinates map cleanly into the active VIEW viewport (or full pixel screen).
        /// </summary>
        public void SetLogicalWindow(double x1, double y1, double x2, double y2, bool screenCoords)
        {
            double minX = Math.Min(x1, x2);
            double maxX = Math.Max(x1, x2);
            double minY = Math.Min(y1, y2);
            double maxY = Math.Max(y1, y2);
            if (Math.Abs(maxX - minX) < 1e-12 || Math.Abs(maxY - minY) < 1e-12) return;

            lock (_lock)
            {
                _windowActive = true;
                _windowIsScreen = screenCoords;
                _windowMinX = minX;
                _windowMaxX = maxX;
                _windowMinY = minY;
                _windowMaxY = maxY;
                _lastLogicalX = (minX + maxX) * 0.5;
                _lastLogicalY = (minY + maxY) * 0.5;
                _hasLastLogical = true;
                var (cx, cy) = MapLogicalPointInternal(_lastLogicalX, _lastLogicalY);
                LastGfxX = cx;
                LastGfxY = cy;
            }
        }

        public void ResetLogicalWindow()
        {
            lock (_lock)
            {
                _windowActive = false;
                _windowIsScreen = false;
                _hasLastLogical = false;
            }
        }

        public (int X, int Y) MapLogicalPoint(double wx, double wy)
        {
            lock (_lock)
            {
                if (!_windowActive) return ((int)Math.Round(wx), (int)Math.Round(wy));
                return MapLogicalPointInternal(wx, wy);
            }
        }

        /// <summary>
        /// Authentic QBasic PMAP(coord, function):
        /// 0 = logical X to physical X, 1 = logical Y to physical Y,
        /// 2 = physical X to logical X, 3 = physical Y to logical Y.
        /// </summary>
        public double PMap(double coord, int func)
        {
            lock (_lock)
            {
                if (!_windowActive) return coord;

                int vpMinX = _gfxClipActive ? _gfxClipMinX : 0;
                int vpMaxX = _gfxClipActive ? _gfxClipMaxX : Math.Max(0, PixelWidth - 1);
                int vpMinY = _gfxClipActive ? _gfxClipMinY : 0;
                int vpMaxY = _gfxClipActive ? _gfxClipMaxY : Math.Max(0, PixelHeight - 1);
                double spanX = Math.Max(1, vpMaxX - vpMinX);
                double spanY = Math.Max(1, vpMaxY - vpMinY);
                double wSpanX = _windowMaxX - _windowMinX;
                double wSpanY = _windowMaxY - _windowMinY;
                if (Math.Abs(wSpanX) < 1e-12 || Math.Abs(wSpanY) < 1e-12) return coord;

                return func switch
                {
                    0 => vpMinX + (coord - _windowMinX) * spanX / wSpanX - _gfxOriginX,
                    1 => (_windowIsScreen
                        ? vpMinY + (coord - _windowMinY) * spanY / wSpanY
                        : vpMaxY - (coord - _windowMinY) * spanY / wSpanY) - _gfxOriginY,
                    2 => _windowMinX + ((coord + _gfxOriginX) - vpMinX) * wSpanX / spanX,
                    3 => _windowIsScreen
                        ? _windowMinY + ((coord + _gfxOriginY) - vpMinY) * wSpanY / spanY
                        : _windowMinY + (vpMaxY - (coord + _gfxOriginY)) * wSpanY / spanY,
                    _ => coord
                };
            }
        }

        private (int X, int Y) MapLogicalPointInternal(double wx, double wy)
        {
            int vpMinX = _gfxClipActive ? _gfxClipMinX : 0;
            int vpMaxX = _gfxClipActive ? _gfxClipMaxX : Math.Max(0, PixelWidth - 1);
            int vpMinY = _gfxClipActive ? _gfxClipMinY : 0;
            int vpMaxY = _gfxClipActive ? _gfxClipMaxY : Math.Max(0, PixelHeight - 1);

            double px = vpMinX + (wx - _windowMinX) * (vpMaxX - vpMinX) / (_windowMaxX - _windowMinX);
            double py = _windowIsScreen
                ? vpMinY + (wy - _windowMinY) * (vpMaxY - vpMinY) / (_windowMaxY - _windowMinY)
                : vpMaxY - (wy - _windowMinY) * (vpMaxY - vpMinY) / (_windowMaxY - _windowMinY);

            return ((int)Math.Round(px) - _gfxOriginX, (int)Math.Round(py) - _gfxOriginY);
        }

        public bool GetLastLogicalPoint(out double wx, out double wy)
        {
            lock (_lock)
            {
                if (_windowActive && _hasLastLogical)
                {
                    wx = _lastLogicalX;
                    wy = _lastLogicalY;
                    return true;
                }
                wx = LastGfxX;
                wy = LastGfxY;
                return false;
            }
        }

        public void SetLastLogicalPoint(double wx, double wy)
        {
            lock (_lock)
            {
                _lastLogicalX = wx;
                _lastLogicalY = wy;
                _hasLastLogical = true;
            }
        }

        public void MapLogicalCircleRadii(double radius, double? aspect, out double rxPx, out double ryPx)
        {
            lock (_lock)
            {
                double r = Math.Abs(radius);
                double a = aspect.HasValue ? Math.Abs(aspect.Value) : GetDefaultCircleAspect();
                if (a <= 1e-6) a = GetDefaultCircleAspect();

                if (!_windowActive)
                {
                    rxPx = a <= 1.0 ? r : r / a;
                    ryPx = a <= 1.0 ? r * a : r;
                    return;
                }

                int vpSpanX = Math.Max(1, (_gfxClipActive ? _gfxClipMaxX : PixelWidth - 1) - (_gfxClipActive ? _gfxClipMinX : 0));
                int vpSpanY = Math.Max(1, (_gfxClipActive ? _gfxClipMaxY : PixelHeight - 1) - (_gfxClipActive ? _gfxClipMinY : 0));
                double scaleX = vpSpanX / (_windowMaxX - _windowMinX);
                double scaleY = vpSpanY / (_windowMaxY - _windowMinY);

                if (aspect.HasValue)
                {
                    rxPx = (a <= 1.0 ? r : r / a) * scaleX;
                    ryPx = (a <= 1.0 ? r * a : r) * scaleY;
                }
                else
                {
                    double defAspect = GetDefaultCircleAspect();
                    rxPx = r * scaleX;
                    ryPx = r * scaleX * defAspect;
                }
            }
        }

        private bool IsInsideClip(int px, int py)
        {
            if ((uint)px >= (uint)PixelWidth || (uint)py >= (uint)PixelHeight) return false;
            if (!_gfxClipActive) return true;
            return px >= _gfxClipMinX && px <= _gfxClipMaxX && py >= _gfxClipMinY && py <= _gfxClipMaxY;
        }

        private void EnsurePixelBuffer()
        {
            if (_pagePixels[ActivePage].Length != PixelWidth * PixelHeight)
            {
                _pagePixels[ActivePage] = new byte[PixelWidth * PixelHeight];
            }
        }

        private void SetPixelUnsafe(int x, int y, byte color)
        {
            int px = x + _gfxOriginX;
            int py = y + _gfxOriginY;
            if (IsInsideClip(px, py))
            {
                _pagePixels[ActivePage][py * PixelWidth + px] = color;
            }
        }

        public int GetPixelColor(int x, int y)
        {
            lock (_lock)
            {
                var pixels = ActivePixels;
                int px = x + _gfxOriginX;
                int py = y + _gfxOriginY;
                if (pixels.Length == 0 || (uint)px >= (uint)PixelWidth || (uint)py >= (uint)PixelHeight)
                    return -1;
                return pixels[py * PixelWidth + px];
            }
        }

        public void DrawPset(int x, int y, int colorIndex)
        {
            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                SetPixelUnsafe(x, y, (byte)(colorIndex & 0xFF));
                _pageDirty[ActivePage] = true;
                LastGfxX = x;
                LastGfxY = y;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        public void DrawLine(int x1, int y1, int x2, int y2, int colorIndex, bool isBox = false, bool filled = false)
        {
            byte col = (byte)(colorIndex & 0xFF);
            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                if (isBox)
                {
                    int minX = Math.Min(x1, x2);
                    int maxX = Math.Max(x1, x2);
                    int minY = Math.Min(y1, y2);
                    int maxY = Math.Max(y1, y2);

                    if (filled)
                    {
                        int clipX0 = _gfxClipActive ? _gfxClipMinX : 0;
                        int clipX1 = _gfxClipActive ? _gfxClipMaxX : PixelWidth - 1;
                        int clipY0 = _gfxClipActive ? _gfxClipMinY : 0;
                        int clipY1 = _gfxClipActive ? _gfxClipMaxY : PixelHeight - 1;
                        int pMinX = minX + _gfxOriginX;
                        int pMaxX = maxX + _gfxOriginX;
                        int pMinY = minY + _gfxOriginY;
                        int pMaxY = maxY + _gfxOriginY;
                        int cMinX = Math.Clamp(pMinX, clipX0, clipX1);
                        int cMaxX = Math.Clamp(pMaxX, clipX0, clipX1);
                        int cMinY = Math.Clamp(pMinY, clipY0, clipY1);
                        int cMaxY = Math.Clamp(pMaxY, clipY0, clipY1);
                        if (pMinX <= clipX1 && pMaxX >= clipX0 && pMinY <= clipY1 && pMaxY >= clipY0)
                        {
                            for (int y = cMinY; y <= cMaxY; y++)
                            {
                                int rowOff = y * PixelWidth;
                                for (int x = cMinX; x <= cMaxX; x++)
                                    pixels[rowOff + x] = col;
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

                _pageDirty[ActivePage] = true;
                LastGfxX = x2;
                LastGfxY = y2;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>
        /// Authentic QBasic default pixel aspect ratio for CIRCLE (4 * H / (3 * W)):
        /// SCREEN 9/10 (640x350) = 35/48 (~0.729), SCREEN 1/7/13 (320x200) = 5/6, SCREEN 2/8 (640x200) = 5/12, SCREEN 11/12 = 1.0.
        /// </summary>
        private double GetDefaultCircleAspect()
        {
            if (PixelWidth <= 0 || PixelHeight <= 0) return 1.0;
            return (4.0 * PixelHeight) / (3.0 * PixelWidth);
        }

        private void DrawLineUnsafe(int x1, int y1, int x2, int y2, byte col)
        {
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

        public void DrawCircle(int cx, int cy, int radius, int colorIndex) =>
            DrawCircle(cx, cy, (double)radius, colorIndex, null, null, null);

        public void DrawCircle(int cx, int cy, double radius, int colorIndex, double? startAngle = null, double? endAngle = null, double? aspect = null)
        {
            double a = aspect.HasValue ? Math.Abs(aspect.Value) : GetDefaultCircleAspect();
            if (a <= 1e-6) a = GetDefaultCircleAspect();
            double rx = a <= 1.0 ? radius : radius / a;
            double ry = a <= 1.0 ? radius * a : radius;
            DrawCirclePixels(cx, cy, rx, ry, colorIndex, startAngle, endAngle);
        }

        public void DrawCirclePixels(int cx, int cy, double rx, double ry, int colorIndex, double? startAngle = null, double? endAngle = null)
        {
            byte col = (byte)(colorIndex & 0xFF);
            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                if (rx <= 0.0 && ry <= 0.0)
                {
                    SetPixelUnsafe(cx, cy, col);
                }
                else
                {
                    bool isArc = startAngle.HasValue || endAngle.HasValue;
                    if (!isArc)
                    {
                        // Connected gap-free ellipse rasterization (safe for subsequent PAINT flood fills)
                        int iRx = (int)Math.Round(rx);
                        int iRy = (int)Math.Round(ry);
                        if (iRx <= 0 && iRy <= 0)
                        {
                            SetPixelUnsafe(cx, cy, col);
                        }
                        else
                        {
                            int steps = Math.Max(24, (int)Math.Ceiling(2.0 * Math.PI * Math.Max(rx, ry) * 2.0));
                            int prevX = cx + (int)Math.Round(rx);
                            int prevY = cy;
                            for (int i = 1; i <= steps; i++)
                            {
                                double theta = (2.0 * Math.PI * i) / steps;
                                int px = cx + (int)Math.Round(rx * Math.Cos(theta));
                                int py = cy - (int)Math.Round(ry * Math.Sin(theta));
                                DrawLineUnsafe(prevX, prevY, px, py, col);
                                prevX = px;
                                prevY = py;
                            }
                        }
                    }
                    else
                    {
                        const double TwoPi = 2.0 * Math.PI;
                        double rawStart = startAngle ?? 0.0;
                        double rawEnd = endAngle ?? TwoPi;
                        bool drawStartRay = rawStart < 0.0;
                        bool drawEndRay = rawEnd < 0.0;

                        double s = Math.Abs(rawStart) % TwoPi;
                        double e = Math.Abs(rawEnd) % TwoPi;
                        if (startAngle == null) s = 0.0;
                        if (endAngle == null) e = TwoPi;
                        else if (e <= s) e += TwoPi;

                        double sweep = e - s;
                        int steps = Math.Max(8, (int)Math.Ceiling(sweep * Math.Max(rx, ry) * 2.0));

                        int startX = cx + (int)Math.Round(rx * Math.Cos(s));
                        int startY = cy - (int)Math.Round(ry * Math.Sin(s));
                        int prevX = startX, prevY = startY;
                        SetPixelUnsafe(startX, startY, col);
                        for (int i = 1; i <= steps; i++)
                        {
                            double theta = s + (sweep * i) / steps;
                            int px = cx + (int)Math.Round(rx * Math.Cos(theta));
                            int py = cy - (int)Math.Round(ry * Math.Sin(theta));
                            if (px != prevX || py != prevY)
                            {
                                SetPixelUnsafe(px, py, col);
                                prevX = px;
                                prevY = py;
                            }
                        }
                        if (drawStartRay) DrawLineUnsafe(cx, cy, startX, startY, col);
                        if (drawEndRay) DrawLineUnsafe(cx, cy, prevX, prevY, col);
                    }
                }

                _pageDirty[ActivePage] = true;
                LastGfxX = cx;
                LastGfxY = cy;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        public void DrawPaint(int startX, int startY, int fillColorIndex, int? borderColorIndex = null)
        {
            byte fill = (byte)(fillColorIndex & 0xFF);
            bool notify = false;
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                LastGfxX = startX;
                LastGfxY = startY;
                LastGfxColor = fill;
                if ((uint)startX >= (uint)PixelWidth || (uint)startY >= (uint)PixelHeight) return;

                byte targetColor = pixels[startY * PixelWidth + startX];
                if (borderColorIndex.HasValue)
                {
                    byte border = (byte)(borderColorIndex.Value & 0xFF);
                    if (targetColor == border) return;
                    if (targetColor == fill)
                    {
                        ScanlineBorderFill(pixels, startX, startY, fill, border);
                    }
                    else
                    {
                        ScanlineFloodFill(pixels, startX, startY, fill, p => p != border && p != fill);
                    }
                }
                else
                {
                    if (targetColor == fill) return;
                    ScanlineFloodFill(pixels, startX, startY, fill, p => p != fill);
                }

                _pageDirty[ActivePage] = true;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        private void ScanlineBorderFill(byte[] pixels, int sx, int sy, byte fill, byte border)
        {
            int width = PixelWidth;
            int height = PixelHeight;
            bool[] visited = new bool[width * height];
            var stack = new Stack<(int X, int Y)>();
            stack.Push((sx, sy));
            int safety = width * height;

            while (stack.Count > 0 && safety-- > 0)
            {
                var (x, y) = stack.Pop();
                if ((uint)y >= (uint)height) continue;

                int row = y * width;
                if (visited[row + x] || pixels[row + x] == border) continue;

                int lx = x;
                while (lx >= 0 && !visited[row + lx] && pixels[row + lx] != border) lx--;
                lx++;

                int rx = x;
                while (rx < width && !visited[row + rx] && pixels[row + rx] != border) rx++;
                rx--;

                if (lx > rx) continue;

                bool spanAbove = false, spanBelow = false;
                for (int px = lx; px <= rx; px++)
                {
                    visited[row + px] = true;
                    pixels[row + px] = fill;

                    if (y > 0)
                    {
                        int aboveIdx = (y - 1) * width + px;
                        bool aboveOk = !visited[aboveIdx] && pixels[aboveIdx] != border;
                        if (!spanAbove && aboveOk) { stack.Push((px, y - 1)); spanAbove = true; }
                        else if (spanAbove && !aboveOk) spanAbove = false;
                    }
                    if (y < height - 1)
                    {
                        int belowIdx = (y + 1) * width + px;
                        bool belowOk = !visited[belowIdx] && pixels[belowIdx] != border;
                        if (!spanBelow && belowOk) { stack.Push((px, y + 1)); spanBelow = true; }
                        else if (spanBelow && !belowOk) spanBelow = false;
                    }
                }
            }
        }

        private void ScanlineFloodFill(byte[] pixels, int sx, int sy, byte fill, Func<byte, bool> canFill)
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
                while (lx >= 0 && canFill(pixels[row + lx])) lx--;
                lx++;

                int rx = x;
                while (rx < PixelWidth && canFill(pixels[row + rx])) rx++;
                rx--;

                if (lx > rx) continue;

                bool spanAbove = false, spanBelow = false;
                for (int px = lx; px <= rx; px++)
                {
                    pixels[row + px] = fill;

                    if (y > 0)
                    {
                        bool aboveOk = canFill(pixels[(y - 1) * PixelWidth + px]);
                        if (!spanAbove && aboveOk) { stack.Push((px, y - 1)); spanAbove = true; }
                        else if (spanAbove && !aboveOk) spanAbove = false;
                    }
                    if (y < PixelHeight - 1)
                    {
                        bool belowOk = canFill(pixels[(y + 1) * PixelWidth + px]);
                        if (!spanBelow && belowOk) { stack.Push((px, y + 1)); spanBelow = true; }
                        else if (spanBelow && !belowOk) spanBelow = false;
                    }
                }
            }
        }

        private bool IsFourPlanePlanarMode() =>
            ScreenModeNumber == 7 || ScreenModeNumber == 8 || ScreenModeNumber == 9 || ScreenModeNumber == 12;

        /// <summary>
        /// Authentic QBasic GET (x1, y1)-(x2, y2), array binary sprite capture.
        /// - SCREEN 13 (8bpp): 2-byte LE widthInBits (w*8), 2-byte LE height (h), w*h packed palette bytes.
        /// - SCREEN 7/8/9/12 (4bpp planar): 2-byte LE widthInPixels (w), 2-byte LE height (h),
        ///   and per row: 4 bit-planes of ceil(w/8) bytes (MSB = leftmost pixel).
        /// - SCREEN 1 (2bpp): 2-byte LE widthInBits (w*2), 2-byte LE height (h), ceil(w*2/8) B/row.
        /// - SCREEN 2/3/4/11 (1bpp): 2-byte LE widthInBits (w), 2-byte LE height (h), ceil(w/8) B/row.
        /// </summary>
        public byte[] CaptureSpriteBytes(int x1, int y1, int x2, int y2)
        {
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                int minX = Math.Clamp(Math.Min(x1, x2), 0, PixelWidth - 1);
                int maxX = Math.Clamp(Math.Max(x1, x2), 0, PixelWidth - 1);
                int minY = Math.Clamp(Math.Min(y1, y2), 0, PixelHeight - 1);
                int maxY = Math.Clamp(Math.Max(y1, y2), 0, PixelHeight - 1);

                int w = maxX - minX + 1;
                int h = maxY - minY + 1;

                if (IsFourPlanePlanarMode())
                {
                    int planeBytes = (w + 7) / 8;
                    int rowStride = planeBytes * 4;
                    byte[] buf = new byte[4 + h * rowStride];
                    buf[0] = (byte)(w & 0xFF);
                    buf[1] = (byte)((w >> 8) & 0xFF);
                    buf[2] = (byte)(h & 0xFF);
                    buf[3] = (byte)((h >> 8) & 0xFF);

                    for (int y = 0; y < h; y++)
                    {
                        int srcRow = (minY + y) * PixelWidth;
                        int dstRow = 4 + y * rowStride;
                        for (int x = 0; x < w; x++)
                        {
                            byte c = (byte)(pixels[srcRow + minX + x] & 0x0F);
                            int byteOff = x >> 3;
                            byte bit = (byte)(0x80 >> (x & 7));
                            if ((c & 1) != 0) buf[dstRow + byteOff] |= bit;
                            if ((c & 2) != 0) buf[dstRow + planeBytes + byteOff] |= bit;
                            if ((c & 4) != 0) buf[dstRow + 2 * planeBytes + byteOff] |= bit;
                            if ((c & 8) != 0) buf[dstRow + 3 * planeBytes + byteOff] |= bit;
                        }
                    }
                    return buf;
                }

                if (ModeSpec.BitDepthBpp == 2)
                {
                    int rowBytes = (w * 2 + 7) / 8;
                    int widthBits = w * 2;
                    byte[] buf = new byte[4 + h * rowBytes];
                    buf[0] = (byte)(widthBits & 0xFF);
                    buf[1] = (byte)((widthBits >> 8) & 0xFF);
                    buf[2] = (byte)(h & 0xFF);
                    buf[3] = (byte)((h >> 8) & 0xFF);
                    for (int y = 0; y < h; y++)
                    {
                        int srcRow = (minY + y) * PixelWidth;
                        int dstRow = 4 + y * rowBytes;
                        for (int x = 0; x < w; x++)
                        {
                            byte c = (byte)(pixels[srcRow + minX + x] & 0x03);
                            int shift = 6 - ((x & 3) * 2);
                            buf[dstRow + (x >> 2)] |= (byte)(c << shift);
                        }
                    }
                    return buf;
                }

                if (ModeSpec.BitDepthBpp == 1)
                {
                    int rowBytes = (w + 7) / 8;
                    byte[] buf = new byte[4 + h * rowBytes];
                    buf[0] = (byte)(w & 0xFF);
                    buf[1] = (byte)((w >> 8) & 0xFF);
                    buf[2] = (byte)(h & 0xFF);
                    buf[3] = (byte)((h >> 8) & 0xFF);
                    for (int y = 0; y < h; y++)
                    {
                        int srcRow = (minY + y) * PixelWidth;
                        int dstRow = 4 + y * rowBytes;
                        for (int x = 0; x < w; x++)
                        {
                            if ((pixels[srcRow + minX + x] & 0x01) != 0)
                                buf[dstRow + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                        }
                    }
                    return buf;
                }

                // SCREEN 13 (8bpp packed)
                int widthHeader = ScreenModeNumber == 13 ? w * 8 : w;
                byte[] packed = new byte[4 + w * h];
                packed[0] = (byte)(widthHeader & 0xFF);
                packed[1] = (byte)((widthHeader >> 8) & 0xFF);
                packed[2] = (byte)(h & 0xFF);
                packed[3] = (byte)((h >> 8) & 0xFF);

                int dst = 4;
                for (int y = minY; y <= maxY; y++)
                {
                    int rowOff = y * PixelWidth;
                    for (int x = minX; x <= maxX; x++)
                    {
                        packed[dst++] = pixels[rowOff + x];
                    }
                }
                return packed;
            }
        }

        private static byte ApplyPutAction(byte dst, byte sp, PutAction action, byte mask)
        {
            byte res = action switch
            {
                PutAction.Pset => sp,
                PutAction.Preset => (byte)(~sp),
                PutAction.Xor => (byte)(dst ^ sp),
                PutAction.Or => (byte)(dst | sp),
                PutAction.And => (byte)(dst & sp),
                _ => (byte)(dst ^ sp)
            };
            return (byte)(res & mask);
        }

        /// <summary>
        /// Authentic QBasic PUT (x, y), array [, PSET|PRESET|XOR|OR|AND] sprite blitting.
        /// Supports runtime GET buffers, genuine DOS BSAVE'd .SQR/.PIC sprite files, and
        /// embedded DATA/READ integer arrays in 8bpp packed (SCREEN 13), 4-plane EGA/VGA planar
        /// (SCREEN 7/8/9/12), 2bpp CGA (SCREEN 1), and 1bpp monochrome modes.
        /// </summary>
        public void BlitSpriteBytes(int dstX, int dstY, byte[] spriteBytes, PutAction action)
        {
            if (spriteBytes == null || spriteBytes.Length < 4) return;

            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                dstX += _gfxOriginX;
                dstY += _gfxOriginY;
                LastGfxX = dstX;
                LastGfxY = dstY;
                int rawW = spriteBytes[0] | (spriteBytes[1] << 8);
                int h = spriteBytes[2] | (spriteBytes[3] << 8);
                if (rawW <= 0 || h <= 0) return;

                if (IsFourPlanePlanarMode())
                {
                    int w = rawW;
                    if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;
                    int planeBytes = (w + 7) / 8;
                    int rowStride = planeBytes * 4;
                    int len = spriteBytes.Length;

                    for (int y = 0; y < h; y++)
                    {
                        int py = dstY + y;
                        if ((uint)py >= (uint)PixelHeight || (_gfxClipActive && (py < _gfxClipMinY || py > _gfxClipMaxY))) continue;
                        int rowSrc = 4 + y * rowStride;
                        if (rowSrc >= len) break;
                        int rowDst = py * PixelWidth;

                        for (int x = 0; x < w; x++)
                        {
                            int px = dstX + x;
                            if (!IsInsideClip(px, py)) continue;

                            int byteOff = x >> 3;
                            int bitMask = 0x80 >> (x & 7);
                            byte sp = 0;
                            if (rowSrc + byteOff < len && (spriteBytes[rowSrc + byteOff] & bitMask) != 0) sp |= 1;
                            if (rowSrc + planeBytes + byteOff < len && (spriteBytes[rowSrc + planeBytes + byteOff] & bitMask) != 0) sp |= 2;
                            if (rowSrc + 2 * planeBytes + byteOff < len && (spriteBytes[rowSrc + 2 * planeBytes + byteOff] & bitMask) != 0) sp |= 4;
                            if (rowSrc + 3 * planeBytes + byteOff < len && (spriteBytes[rowSrc + 3 * planeBytes + byteOff] & bitMask) != 0) sp |= 8;

                            int idx = rowDst + px;
                            pixels[idx] = ApplyPutAction(pixels[idx], sp, action, 0x0F);
                        }
                    }
                }
                else if (ModeSpec.BitDepthBpp == 2)
                {
                    int w = (rawW >= 2 && (rawW % 2 == 0)) ? rawW / 2 : rawW;
                    if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;
                    int rowBytes = (w * 2 + 7) / 8;
                    for (int y = 0; y < h; y++)
                    {
                        int py = dstY + y;
                        if ((uint)py >= (uint)PixelHeight || (_gfxClipActive && (py < _gfxClipMinY || py > _gfxClipMaxY))) continue;
                        int rowSrc = 4 + y * rowBytes;
                        int rowDst = py * PixelWidth;
                        for (int x = 0; x < w; x++)
                        {
                            int px = dstX + x;
                            if (!IsInsideClip(px, py)) continue;
                            int bIdx = rowSrc + (x >> 2);
                            if (bIdx >= spriteBytes.Length) break;
                            int shift = 6 - ((x & 3) * 2);
                            byte sp = (byte)((spriteBytes[bIdx] >> shift) & 0x03);
                            int idx = rowDst + px;
                            pixels[idx] = ApplyPutAction(pixels[idx], sp, action, 0x03);
                        }
                    }
                }
                else if (ModeSpec.BitDepthBpp == 1)
                {
                    int w = rawW;
                    if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;
                    int rowBytes = (w + 7) / 8;
                    for (int y = 0; y < h; y++)
                    {
                        int py = dstY + y;
                        if ((uint)py >= (uint)PixelHeight || (_gfxClipActive && (py < _gfxClipMinY || py > _gfxClipMaxY))) continue;
                        int rowSrc = 4 + y * rowBytes;
                        int rowDst = py * PixelWidth;
                        for (int x = 0; x < w; x++)
                        {
                            int px = dstX + x;
                            if (!IsInsideClip(px, py)) continue;
                            int bIdx = rowSrc + (x >> 3);
                            if (bIdx >= spriteBytes.Length) break;
                            byte sp = (byte)(((spriteBytes[bIdx] & (0x80 >> (x & 7))) != 0) ? 1 : 0);
                            int idx = rowDst + px;
                            pixels[idx] = ApplyPutAction(pixels[idx], sp, action, 0x01);
                        }
                    }
                }
                else
                {
                    // In SCREEN 13 (8bpp), QBasic stores width in bits (w * 8). Handle both w*8 and plain w gracefully.
                    int w = (ScreenModeNumber == 13 && rawW >= 8 && (rawW % 8 == 0)) ? rawW / 8 : rawW;
                    if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;

                    int src = 4;
                    for (int y = 0; y < h; y++)
                    {
                        int py = dstY + y;
                        if ((uint)py >= (uint)PixelHeight || (_gfxClipActive && (py < _gfxClipMinY || py > _gfxClipMaxY)))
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
                            if (!IsInsideClip(px, py)) continue;

                            int idx = rowOff + px;
                            pixels[idx] = ApplyPutAction(pixels[idx], sp, action, 0xFF);
                        }
                    }
                }

                _pageDirty[ActivePage] = true;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>Reads a pixel color from the currently displayed VisualPage (for diagnostics/tests).</summary>
        public int GetVisualPixelColor(int x, int y)
        {
            lock (_lock)
            {
                var pixels = VisualPixels;
                if (pixels.Length == 0 || (uint)x >= (uint)PixelWidth || (uint)y >= (uint)PixelHeight)
                    return -1;
                return pixels[y * PixelWidth + x];
            }
        }

        /// <summary>Counts non-zero pixels on the currently displayed VisualPage (or a specific page).</summary>
        public int CountNonZeroPixels(int? page = null)
        {
            lock (_lock)
            {
                int p = page.HasValue ? Math.Clamp(page.Value, 0, Math.Max(0, TotalPages - 1)) : VisualPage;
                var pixels = _pagePixels[p];
                int count = 0;
                for (int i = 0; i < pixels.Length; i++)
                    if (pixels[i] != 0) count++;
                return count;
            }
        }

        /// <summary>Reads raw pixel bytes from VGA framebuffer (for DEF SEG = &amp;HA000 + BSAVE).</summary>
        public byte[] ReadVideoMemory(int offset, int length)
        {
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                int len = Math.Clamp(length, 0, Math.Max(0, pixels.Length - Math.Max(0, offset)));
                byte[] res = new byte[len];
                if (len > 0 && offset >= 0) Array.Copy(pixels, offset, res, 0, len);
                return res;
            }
        }

        /// <summary>Writes raw pixel bytes into VGA framebuffer (for DEF SEG = &amp;HA000 + BLOAD / POKE).</summary>
        public void WriteVideoMemory(int offset, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                if (offset < 0 || offset >= pixels.Length) return;
                int len = Math.Min(data.Length, pixels.Length - offset);
                Array.Copy(data, 0, pixels, offset, len);
                _pageDirty[ActivePage] = true;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>Zero-allocation single-byte write into VGA Mode 13h / active graphics VRAM (used by POKE).</summary>
        public void WriteVideoMemoryByte(int offset, byte value)
        {
            bool notify;
            lock (_lock)
            {
                EnsurePixelBuffer();
                var pixels = ActivePixels;
                if ((uint)offset >= (uint)pixels.Length) return;
                pixels[offset] = value;
                _pageDirty[ActivePage] = true;
                _graphicsOpsCount++;
                notify = ActivePage == VisualPage;
                if (notify) PixelVersion++;
                Version++;
            }
            if (notify) Changed?.Invoke();
        }

        /// <summary>Returns a copy of the indexed VisualPage pixel buffer (1 byte/pixel) without RGB expansion.</summary>
        public byte[] SnapshotIndexedPixels()
        {
            lock (_lock)
            {
                var pixels = VisualPixels;
                if (!IsGraphicsMode || pixels.Length == 0) return Array.Empty<byte>();
                byte[] copy = new byte[pixels.Length];
                System.Buffer.BlockCopy(pixels, 0, copy, 0, pixels.Length);
                return copy;
            }
        }

        /// <summary>Returns a 768-byte RGB palette snapshot (256 × 3 bytes), applying monochrome phosphor mapping if active.</summary>
        public byte[] SnapshotPaletteRgb(SystemConfig config)
        {
            lock (_lock)
            {
                byte[] pal = new byte[256 * 3];
                var mon = config?.ActiveMonitor;
                bool isGreen = mon?.Id == MonitorProfileId.HerculesGreen;
                bool isAmber = mon?.Id == MonitorProfileId.MdaAmber;
                if (!isGreen && !isAmber)
                {
                    System.Buffer.BlockCopy(_paletteRgb, 0, pal, 0, pal.Length);
                    return pal;
                }
                for (int i = 0; i < 256; i++)
                {
                    int o = i * 3;
                    byte r = _paletteRgb[o], g = _paletteRgb[o + 1], b = _paletteRgb[o + 2];
                    int lum = (r * 30 + g * 59 + b * 11) / 100;
                    if (lum == 0) continue;
                    if (isGreen)
                    {
                        pal[o] = (byte)(lum / 4);
                        pal[o + 1] = (byte)Math.Min(255, Math.Max(80, lum));
                        pal[o + 2] = (byte)(lum / 3);
                    }
                    else
                    {
                        pal[o] = (byte)Math.Min(255, Math.Max(90, lum));
                        pal[o + 1] = (byte)(lum * 0.68);
                        pal[o + 2] = (byte)(lum * 0.08);
                    }
                }
                return pal;
            }
        }

        public sealed record GraphicsFrameSnapshot(
            bool IsGraphicsMode,
            int ScreenMode,
            int Width,
            int Height,
            long PixelVersion,
            long PaletteVersion,
            long ResetVersion,
            byte[] Pixels,
            byte[] PaletteRgb);

        /// <summary>
        /// Captures graphics mode metadata (and optionally pixel/palette copies) atomically under a single lock
        /// so UI renderers never observe torn PixelVersion / PaletteVersion / mode transitions.
        /// </summary>
        public GraphicsFrameSnapshot SnapshotGraphicsFrame(SystemConfig config, bool includePixels, bool includePalette)
        {
            lock (_lock)
            {
                bool isGfx = IsGraphicsMode;
                byte[] pixels = Array.Empty<byte>();
                if (includePixels && isGfx)
                {
                    var vis = VisualPixels;
                    if (vis.Length > 0)
                    {
                        pixels = new byte[vis.Length];
                        System.Buffer.BlockCopy(vis, 0, pixels, 0, vis.Length);
                    }
                }

                byte[] pal = Array.Empty<byte>();
                if (includePalette && isGfx)
                {
                    pal = new byte[256 * 3];
                    var mon = config?.ActiveMonitor;
                    bool isGreen = mon?.Id == MonitorProfileId.HerculesGreen;
                    bool isAmber = mon?.Id == MonitorProfileId.MdaAmber;
                    if (!isGreen && !isAmber)
                    {
                        System.Buffer.BlockCopy(_paletteRgb, 0, pal, 0, pal.Length);
                    }
                    else
                    {
                        for (int i = 0; i < 256; i++)
                        {
                            int o = i * 3;
                            byte r = _paletteRgb[o], g = _paletteRgb[o + 1], b = _paletteRgb[o + 2];
                            int lum = (r * 30 + g * 59 + b * 11) / 100;
                            if (lum == 0) continue;
                            if (isGreen)
                            {
                                pal[o] = (byte)(lum / 4);
                                pal[o + 1] = (byte)Math.Min(255, Math.Max(80, lum));
                                pal[o + 2] = (byte)(lum / 3);
                            }
                            else
                            {
                                pal[o] = (byte)Math.Min(255, Math.Max(90, lum));
                                pal[o + 1] = (byte)(lum * 0.68);
                                pal[o + 2] = (byte)(lum * 0.08);
                            }
                        }
                    }
                }

                return new GraphicsFrameSnapshot(
                    isGfx,
                    ScreenModeNumber,
                    PixelWidth,
                    PixelHeight,
                    PixelVersion,
                    PaletteVersion,
                    ResetVersion,
                    pixels,
                    pal);
            }
        }

        /// <summary>
        /// Renders the currently displayed VisualPage indexed pixel buffer to an RGBA byte array (4 bytes/pixel)
        /// using the active VGA 256-color palette (or monochrome phosphor palette if MDA/Hercules).
        /// </summary>
        public byte[] SnapshotRgbaPixels(SystemConfig config)
        {
            lock (_lock)
            {
                var pixels = VisualPixels;
                if (!IsGraphicsMode || pixels.Length == 0) return Array.Empty<byte>();
                byte[] rgba = new byte[pixels.Length * 4];
                var mon = config?.ActiveMonitor;
                bool isGreen = mon?.Id == MonitorProfileId.HerculesGreen;
                bool isAmber = mon?.Id == MonitorProfileId.MdaAmber;

                for (int i = 0; i < pixels.Length; i++)
                {
                    byte idx = pixels[i];
                    int dst = i * 4;
                    byte r = _paletteRgb[idx * 3];
                    byte g = _paletteRgb[idx * 3 + 1];
                    byte b = _paletteRgb[idx * 3 + 2];

                    if (isGreen || isAmber)
                    {
                        int lum = (r * 30 + g * 59 + b * 11) / 100;
                        if (lum == 0)
                        {
                            rgba[dst] = 0; rgba[dst + 1] = 0; rgba[dst + 2] = 0; rgba[dst + 3] = 255;
                            continue;
                        }
                        if (isGreen)
                        {
                            rgba[dst] = (byte)(lum / 4);
                            rgba[dst + 1] = (byte)Math.Min(255, Math.Max(80, lum));
                            rgba[dst + 2] = (byte)(lum / 3);
                        }
                        else
                        {
                            rgba[dst] = (byte)Math.Min(255, Math.Max(90, lum));
                            rgba[dst + 1] = (byte)(lum * 0.68);
                            rgba[dst + 2] = (byte)(lum * 0.08);
                        }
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
            bool notify;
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
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        public void PrintTab(int column)
        {
            bool notify;
            lock (_lock)
            {
                int target = Math.Clamp(column, 1, Columns);
                if (target < CursorCol) NewLineInternal();
                while (CursorCol < target) WriteCharInternal(' ');
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        public void WriteText(string text, bool appendNewLine = false)
        {
            bool notify;
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(text))
                {
                    var cells = ActiveCells;
                    int idx = 0;
                    while (idx < text.Length)
                    {
                        char rawCh = text[idx];
                        if (rawCh == '\0') { idx++; continue; }
                        char ch = (rawCh >= 1 && rawCh <= 31 && rawCh != '\r' && rawCh != '\n' && rawCh != '\b' && rawCh != '\t')
                            ? Cp437.ByteToUnicode((byte)rawCh)
                            : rawCh;
                        if (ch == '\r')
                        {
                            CursorCol = 1;
                            _pendingWrap = false;
                            idx++;
                        }
                        else if (ch == '\n')
                        {
                            NewLineInternal();
                            idx++;
                        }
                        else if (ch == '\t')
                        {
                            int spaces = 8 - ((CursorCol - 1) % 8);
                            for (int s = 0; s < spaces; s++) WriteCharInternal(' ');
                            idx++;
                        }
                        else if (ch == '\b')
                        {
                            if (_pendingWrap)
                            {
                                _pendingWrap = false;
                                cells[CursorRow - 1, CursorCol - 1] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                                RasterizeCharToPixelsInternal(CursorRow - 1, CursorCol - 1, ' ', CurrentForeground);
                            }
                            else if (CursorCol > 1)
                            {
                                CursorCol--;
                                cells[CursorRow - 1, CursorCol - 1] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                                RasterizeCharToPixelsInternal(CursorRow - 1, CursorCol - 1, ' ', CurrentForeground);
                            }
                            idx++;
                        }
                        else
                        {
                            // In QBasic graphics modes (e.g. SCREEN 7 40x25), printing a string whose length fits on a
                            // row but exceeds remaining columns from the current CursorCol moves the whole string to col 1
                            // of the next row instead of splitting mid-string.
                            if (IsGraphicsMode && CursorCol > 1)
                            {
                                int segEnd = idx;
                                int segLen = 0;
                                while (segEnd < text.Length)
                                {
                                    char sc = text[segEnd];
                                    if (sc == '\r' || sc == '\n' || sc == '\t' || sc == '\b') break;
                                    if (sc != '\0') segLen++;
                                    segEnd++;
                                }
                                if (_pendingWrap)
                                {
                                    NewLineInternal();
                                }
                                else if (segLen <= Columns && (CursorCol - 1) + segLen > Columns)
                                {
                                    NewLineInternal();
                                }
                            }
                            WriteCharInternal(ch);
                            idx++;
                        }
                    }
                }
                if (appendNewLine)
                {
                    NewLineInternal();
                }
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
        }

        public void AddGraphicsCommand(GraphicsDrawCommand cmd)
        {
            bool notify;
            lock (_lock)
            {
                GraphicsCommands.Add(cmd);
                if (GraphicsCommands.Count > 2000) GraphicsCommands.RemoveAt(0);
                Version++;
                notify = ActivePage == VisualPage;
            }
            if (notify) Changed?.Invoke();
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
            ActiveCells[r0, c0] = new ScreenCell
            {
                Character = ch,
                Foreground = CurrentForeground,
                Background = CurrentBackground,
                Blink = CurrentBlink
            };
            _pageDirty[ActivePage] = true;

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
            var pixels = ActivePixels;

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
                    pixels[rowOff + dstX] = on ? fg : (byte)0;
                }
            }
            if (ActivePage == VisualPage) PixelVersion++;
        }

        private void ScrollGraphicsPixelsUpInternal(int topRow0, int botRow0)
        {
            var pixels = ActivePixels;
            if (!IsGraphicsMode || pixels.Length == 0) return;
            int chH = CharCellPixelHeight;
            int topY = topRow0 * chH;
            int botEndY = Math.Min(PixelHeight, (botRow0 + 1) * chH);
            int shiftBytes = chH * PixelWidth;
            int regionStart = topY * PixelWidth;
            int regionEnd = botEndY * PixelWidth;
            int copyLen = regionEnd - regionStart - shiftBytes;
            if (copyLen > 0)
            {
                Array.Copy(pixels, regionStart + shiftBytes, pixels, regionStart, copyLen);
                Array.Clear(pixels, regionEnd - shiftBytes, shiftBytes);
            }
            else if (regionEnd > regionStart)
            {
                Array.Clear(pixels, regionStart, regionEnd - regionStart);
            }
            if (ActivePage == VisualPage) PixelVersion++;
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
                var cells = ActiveCells;
                int topIdx = ViewPrintTop - 1;
                int botIdx = ViewPrintBottom - 1;
                for (int r = topIdx; r < botIdx; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        cells[r, c] = cells[r + 1, c];
                    }
                }
                for (int c = 0; c < Columns; c++)
                {
                    cells[botIdx, c] = ScreenCell.Blank(CurrentForeground, CurrentBackground);
                }
                ScrollGraphicsPixelsUpInternal(topIdx, botIdx);
                CursorRow = ViewPrintBottom;
            }
        }

        public ScreenCell[,] SnapshotCells(int? page = null)
        {
            lock (_lock)
            {
                int p = page.HasValue ? Math.Clamp(page.Value, 0, Math.Max(0, TotalPages - 1)) : VisualPage;
                var src = _pageCells[p];
                var copy = new ScreenCell[Rows, Columns];
                Array.Copy(src, copy, src.Length);
                return copy;
            }
        }

        public string SnapshotPlainText(int? page = null)
        {
            lock (_lock)
            {
                int p = page.HasValue ? Math.Clamp(page.Value, 0, Math.Max(0, TotalPages - 1)) : VisualPage;
                var cells = _pageCells[p];
                var sb = new StringBuilder();
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        sb.Append(cells[r, c].Character == '\0' ? ' ' : cells[r, c].Character);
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
                var cells = VisualCells;
                int count = 0;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Columns; c++)
                        if (cells[r, c].Character != ' ' && cells[r, c].Character != '\0')
                            count++;
                return count;
            }
        }

        public int CountBlinkingCells()
        {
            lock (_lock)
            {
                var cells = VisualCells;
                int count = 0;
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Columns; c++)
                        if (cells[r, c].Blink && cells[r, c].Character != ' ' && cells[r, c].Character != '\0')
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
