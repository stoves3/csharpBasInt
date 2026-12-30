using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    public class BiosAddressEntry
    {
        public string SegmentOffset { get; init; }
        public int PhysicalAddress { get; init; }
        public int Segment { get; init; }
        public int Offset { get; init; }
        public int ByteLength { get; init; } = 1;
        public string Name { get; init; }
        public string Category { get; init; }
        public string Summary { get; init; }
        public string QBasicExample { get; init; }
        public bool IsIoPort { get; init; }
    }

    public class BiosAddressLiveSnapshot
    {
        public BiosAddressEntry Entry { get; init; }
        public string LiveHex { get; init; }
        public string LiveDecoded { get; init; }
    }

    /// <summary>
    /// Simulated Microsoft Mouse Driver (INT 33h) state.
    /// Uses authentic DOS virtual coordinates (0..639 horizontal in 320px modes, matching CX \ 2 in QBasic/QuickBASIC apps like DEBUILD.BAS).
    /// </summary>
    public class VirtualMouseState
    {
        private readonly object _lock = new object();
        private int _x = 320;
        private int _y = 100;
        private int _buttons; // bit 0 = LMB, bit 1 = RMB, bit 2 = MMB
        private int _minX = 0;
        private int _maxX = 639;
        private int _minY = 0;
        private int _maxY = 199;
        private int _lastMotionX = 320;
        private int _lastMotionY = 100;
        private bool _visible;

        public bool IsInstalled { get; set; } = true;

        public bool Visible
        {
            get { lock (_lock) return _visible; }
            set { lock (_lock) _visible = value; }
        }

        public void Reset(int screenPixelWidth = 320, int screenPixelHeight = 200)
        {
            lock (_lock)
            {
                _minX = 0;
                _maxX = screenPixelWidth <= 320 ? 639 : Math.Max(639, screenPixelWidth - 1);
                _minY = 0;
                _maxY = Math.Max(199, screenPixelHeight - 1);
                _x = (_minX + _maxX) / 2;
                _y = (_minY + _maxY) / 2;
                _lastMotionX = _x;
                _lastMotionY = _y;
                _buttons = 0;
                _visible = false;
            }
        }

        public void SetVirtualPosition(int vx, int vy)
        {
            lock (_lock)
            {
                _x = Math.Clamp(vx, _minX, _maxX);
                _y = Math.Clamp(vy, _minY, _maxY);
            }
        }

        public void SetFromNormalized(double normX, double normY, int screenPixelWidth, int screenPixelHeight)
        {
            lock (_lock)
            {
                int virtualMaxX = screenPixelWidth <= 320 ? 639 : Math.Max(639, screenPixelWidth - 1);
                int virtualMaxY = Math.Max(199, screenPixelHeight - 1);
                int vx = (int)Math.Round(Math.Clamp(normX, 0.0, 1.0) * virtualMaxX);
                int vy = (int)Math.Round(Math.Clamp(normY, 0.0, 1.0) * virtualMaxY);
                _x = Math.Clamp(vx, _minX, _maxX);
                _y = Math.Clamp(vy, _minY, _maxY);
            }
        }

        public void SetButton(int buttonIndex, bool pressed)
        {
            if (buttonIndex < 0 || buttonIndex > 2) return;
            int mask = 1 << buttonIndex;
            lock (_lock)
            {
                if (pressed) _buttons |= mask;
                else _buttons &= ~mask;
            }
        }

        public void SetButtonsMask(int mask)
        {
            lock (_lock) _buttons = mask & 0x07;
        }

        public void SetBoundsX(int minX, int maxX)
        {
            lock (_lock)
            {
                _minX = Math.Min(minX, maxX);
                _maxX = Math.Max(minX, maxX);
                _x = Math.Clamp(_x, _minX, _maxX);
            }
        }

        public void SetBoundsY(int minY, int maxY)
        {
            lock (_lock)
            {
                _minY = Math.Min(minY, maxY);
                _maxY = Math.Max(minY, maxY);
                _y = Math.Clamp(_y, _minY, _maxY);
            }
        }

        public (int X, int Y, int Buttons) GetStatus()
        {
            lock (_lock) return (_x, _y, _buttons);
        }

        public (int DeltaX, int DeltaY) ReadMotionCounters()
        {
            lock (_lock)
            {
                int dx = _x - _lastMotionX;
                int dy = _y - _lastMotionY;
                _lastMotionX = _x;
                _lastMotionY = _y;
                return (dx, dy);
            }
        }
    }

    /// <summary>
    /// Authentic IBM PC 1 MB Real-Mode Memory Map (20-bit physical addressing: seg * 16 + off)
    /// supporting live BIOS Data Area (0040:xxxx / 0000:04xx), Real-Mode Interrupt Vector Table (IVT),
    /// DOS Memory Allocator (INT 21h AH=48h/49h), Custom ISR 9 Keyboard Scan-Code Matrix,
    /// VGA Save Pointer Tables (C000:xxxx), Video RAM (A000:0000 / B800:0000), writable RAM for POKE/PEEK,
    /// and 8253 PIT (0040h/0043h) + VGA DAC (03C8h/03C9h) hardware I/O ports.
    /// </summary>
    public class PcMemoryMap
    {
        private readonly object _lock = new object();
        private readonly byte[] _ram = new byte[0x100000];
        /// <summary>Direct 1 MB conventional RAM backing array for high-speed DGROUP/stack access by X86Cpu.</summary>
        public byte[] RawRam => _ram;
        private readonly Dictionary<int, int> _dosAllocations = new Dictionary<int, int>(); // segment -> paragraphs
        private readonly byte[] _scanCodesDown = new byte[129];
        private byte _keyboardLockFlags; // Bits 4..7 of 0040:0017h (Scroll/Num/Caps/Ins)
        private int _dacWriteIndex;
        private int _dacComponent;
        private byte _dacR, _dacG;
        private int _dacReadIndex;
        private int _dacReadComponent;
        private int _nextDosSegment = 0x7000;
        private int _customIsr9Segment;
        /// <summary>LIM EMS 4.0 expanded memory (page frame at D000h, INT 67h) - always present in the emulated PC.</summary>
        public VirtualEms Ems { get; } = new VirtualEms();
        /// <summary>Sound Blaster DSP, 8237 DMA and SBMIDI driver state.</summary>
        public VirtualAudioHardware Audio { get; } = new VirtualAudioHardware();
        private readonly Queue<byte> _irq1Queue = new Queue<byte>();
        private int _lastSeenIsr9Vector = -1;
        private volatile bool _hasRawIsr9;
        public bool HasRawIsr9 => _hasRawIsr9;
        private volatile bool _irq1Pending;
        public bool HasPendingIrq1 => _irq1Pending;
        private byte _lastScanCodeByte;
        private ushort _pitLatchedCount = 0xFFFF;
        private bool _pitReadHighByte;
        private byte _vgaStatusToggle;

        public bool IsCapsLockOn { get { lock (_lock) return (_keyboardLockFlags & 0x40) != 0; } }
        public bool IsNumLockOn { get { lock (_lock) return (_keyboardLockFlags & 0x20) != 0; } }
        public bool IsScrollLockOn { get { lock (_lock) return (_keyboardLockFlags & 0x10) != 0; } }
        public int CustomIsr9Segment { get { lock (_lock) return _customIsr9Segment; } }

        public PcMemoryMap()
        {
            Audio.ReadPhysical = p => ReadPhysicalRaw(p);
            Reset();
        }

        public void Reset()
        {
            lock (_lock)
            {
                Array.Clear(_ram, 0, _ram.Length);
                _dosAllocations.Clear();
                // Physical keys currently held remain held across a program (re)start.
                _keyboardLockFlags = 0x20; // Default IBM PC boot state: NumLock ON, CapsLock OFF
                _dacWriteIndex = 0;
                _dacComponent = 0;
                _dacReadIndex = 0;
                _dacReadComponent = 0;
                _nextDosSegment = 0x7000;
                _customIsr9Segment = 0;
                _lastScanCodeByte = 0;
                _pitLatchedCount = 0xFFFF;
                _pitReadHighByte = false;
                _irq1Queue.Clear();
                _lastSeenIsr9Vector = -1;
                _hasRawIsr9 = false;
                _irq1Pending = false;
                Ems.Reset();
                Audio.MidiStop();
                Audio.Reset();
                SeedRomAndBiosTablesLocked();
                SeedDeviceDriversLocked();
            }
        }

        private void SeedRomAndBiosTablesLocked()
        {
            // Real-Mode Interrupt Vector Table (0000:0000 - 0000:03FF, 4 bytes per vector: offset LE, segment LE)
            SetInterruptVectorLocked(0x08, 0xF000, 0xFEA5); // IRQ 0 System Timer
            SetInterruptVectorLocked(0x09, 0xF000, 0xE987); // IRQ 1 Keyboard ISR
            SetInterruptVectorLocked(0x10, 0xC000, 0x0010); // VGA Video BIOS
            SetInterruptVectorLocked(0x16, 0xF000, 0xE82E); // Keyboard BIOS
            SetInterruptVectorLocked(0x21, 0x0070, 0x0100); // MS-DOS Kernel Services
            SetInterruptVectorLocked(0x33, 0xC800, 0x0010); // Microsoft Mouse Driver (non-null so MouseInit% detects mouse!)

            // BIOS Keyboard Ring Buffer pointers (0040:001A head, 0040:001C tail)
            WriteWordLocked(0x0041A, 0x001E);
            WriteWordLocked(0x0041C, 0x001E);

            // 0040:00A8 -> VGA Save Pointer Table far pointer: C000:0100 (offset LE, segment LE)
            WriteWordLocked(0x004A8, 0x0100);
            WriteWordLocked(0x004AA, 0xC000);

            // C000:0100 -> Primary VGA Save Pointer Table
            WriteWordLocked(0xC0100, 0x0200); WriteWordLocked(0xC0102, 0xC000); // +00h Video Parameter Table
            WriteWordLocked(0xC0104, 0x0300); WriteWordLocked(0xC0106, 0xC000); // +04h Dynamic Save Area
            WriteWordLocked(0xC0108, 0x0000); WriteWordLocked(0xC010A, 0x0000); // +08h Alpha Aux Char Gen
            WriteWordLocked(0xC010C, 0x0000); WriteWordLocked(0xC010E, 0x0000); // +0Ch Graphics Aux Char Gen
            WriteWordLocked(0xC0110, 0x0400); WriteWordLocked(0xC0112, 0xC000); // +10h Secondary Save Pointer Table

            // C000:0400 -> Secondary VGA Save Pointer Table (inspected by T2.BAS!)
            WriteWordLocked(0xC0400, 0x001A);                                   // +00h Table length (26 bytes)
            WriteWordLocked(0xC0402, 0x0420); WriteWordLocked(0xC0404, 0xC000); // +02h Display Combination Code (DCC)
            WriteWordLocked(0xC0406, 0x0000); WriteWordLocked(0xC0408, 0x0000); // +06h Secondary Alpha Char Gen
            WriteWordLocked(0xC040A, 0x0440); WriteWordLocked(0xC040C, 0xC000); // +0Ah User Palette Profile Table
            WriteWordLocked(0xC040E, 0x0000); WriteWordLocked(0xC0410, 0x0000); // +0Eh Reserved

            // C000:0420 -> DCC Table (VGA Color Analog Display = 08h)
            _ram[0xC0420] = 0x0B; // Number of entries
            _ram[0xC0421] = 0x01; // Version
            _ram[0xC0422] = 0x08; // Max display code
            _ram[0xC0423] = 0x00;

            // C000:0440 -> User Palette Profile Table (VGA BIOS defaults)
            _ram[0xC0440] = 0x01; // Underlining enabled
            WriteWordLocked(0xC0444, 0x0010); // 16 internal palette registers
            WriteWordLocked(0xC0446, 0x0000); // Start index 0
            WriteWordLocked(0xC0448, 0x0460); WriteWordLocked(0xC044A, 0xC000); // Palette table ptr
            WriteWordLocked(0xC044C, 0x0100); // 256 DAC registers

            // C000:0000 -> IBM VGA Option ROM signature (55h AAh)
            _ram[0xC0000] = 0x55;
            _ram[0xC0001] = 0xAA;
            _ram[0xC0002] = 0x40; // 32 KB ROM

            // F000:FFF5 -> IBM PC/AT System BIOS release date string
            byte[] biosDate = Encoding.ASCII.GetBytes("04/21/86");
            for (int i = 0; i < biosDate.Length; i++)
                _ram[0xFFFF5 + i] = biosDate[i];
            _ram[0xFFFFE] = 0xFC; // IBM PC/AT machine model ID byte
        }

        private void SeedDeviceDriversLocked()
        {
            // INT 67h -> EMM device (signature "EMMXXXX0" at segment:000Ah, as checked by DOS programs)
            SetInterruptVectorLocked(0x67, VirtualEms.DeviceSegment, 0x0000);
            byte[] sig = Encoding.ASCII.GetBytes("EMMXXXX0");
            for (int i = 0; i < sig.Length; i++) _ram[VirtualEms.DeviceSegment * 16 + 0x0A + i] = sig[i];
            // INT 80h -> resident SBMIDI MIDI driver (non-zero offset so SETUP.BAS check segment<>0 AND offset<>0 passes)
            SetInterruptVectorLocked(0x80, SbMidiDriverImage.Segment, SbMidiDriverImage.Offset);
            int sbBase = SbMidiDriverImage.Segment * 16 + SbMidiDriverImage.Offset;
            for (int i = 0; i < SbMidiDriverImage.Bytes.Length; i++) _ram[sbBase + i] = SbMidiDriverImage.Bytes[i];
        }

        /// <summary>Physical-address read without host hooks (EMS frame + RAM) - used by DMA.</summary>
        private byte ReadPhysicalRaw(int phys)
        {
            if (VirtualEms.IsFrameAddress(phys)) return Ems.Read(phys);
            return _ram[phys & 0xFFFFF];
        }

        /// <summary>Fast direct conventional RAM read (bypasses BIOS/VRAM hooks; caller knows address is plain RAM such as DGROUP or stack).</summary>
        public byte ReadRamByteDirect(int phys) => _ram[phys & 0xFFFFF];

        /// <summary>Fast bulk write into conventional RAM (DGROUP string bindings, etc.).</summary>
        public void WriteRamBlock(int segment, int offset, byte[] data, int length)
        {
            if (data == null || length <= 0) return;
            int phys = ToPhysicalAddress(segment, offset);
            int count = Math.Min(length, data.Length);
            if (phys + count <= _ram.Length)
            {
                System.Buffer.BlockCopy(data, 0, _ram, phys, count);
            }
            else
            {
                for (int i = 0; i < count; i++)
                    _ram[(phys + i) & 0xFFFFF] = data[i];
            }
        }

        /// <summary>Segment of a user-installed (not BIOS/HLE) INT 9 handler that was placed directly in the vector table, or -1.</summary>
        public bool TryGetCustomIsr9(out int segment, out int offset)
        {
            var (s, o) = GetInterruptVector(0x09);
            segment = s; offset = o;
            return s != 0 && s != 0xF000 && _customIsr9Segment == 0;
        }

        /// <summary>Takes the next pending IRQ 1 scancode (queued while a custom raw-IVT ISR 9 is installed) and latches it on port 60h.</summary>
        public bool TryDequeueIrq1(out byte scancode)
        {
            lock (_lock)
            {
                var (s, o) = GetInterruptVectorUnlocked(0x09);
                int key = (s << 16) | o;
                bool custom = s != 0 && s != 0xF000 && _customIsr9Segment == 0;
                if (!custom) { _lastSeenIsr9Vector = -1; _irq1Queue.Clear(); _irq1Pending = false; scancode = 0; return false; }
                if (key != _lastSeenIsr9Vector)
                {
                    _lastSeenIsr9Vector = key;
                    _irq1Queue.Clear();
                    for (int sc = 1; sc < 128; sc++) if (_scanCodesDown[sc] != 0) _irq1Queue.Enqueue((byte)sc); // keys already held
                }
                if (_irq1Queue.Count == 0) { _irq1Pending = false; scancode = 0; return false; }
                scancode = _irq1Queue.Dequeue();
                _irq1Pending = _irq1Queue.Count > 0;
                _lastScanCodeByte = scancode;
                return true;
            }
        }

        private (int, int) GetInterruptVectorUnlocked(byte n)
        {
            int a = n * 4;
            int off = _ram[a] | (_ram[a + 1] << 8);
            int seg = _ram[a + 2] | (_ram[a + 3] << 8);
            return (seg, off);
        }

        private void SetInterruptVectorLocked(byte intNum, int segment, int offset)
        {
            int ivtAddr = intNum * 4;
            WriteWordLocked(ivtAddr, offset & 0xFFFF);
            WriteWordLocked(ivtAddr + 2, segment & 0xFFFF);
            if (intNum == 0x09)
            {
                int seg16 = segment & 0xFFFF;
                _hasRawIsr9 = seg16 != 0 && seg16 != 0xF000 && _customIsr9Segment == 0;
                if (_hasRawIsr9) _irq1Pending = true;
            }
        }

        public (int Segment, int Offset) GetInterruptVector(byte intNum)
        {
            lock (_lock)
            {
                int ivtAddr = intNum * 4;
                int off = _ram[ivtAddr] | (_ram[ivtAddr + 1] << 8);
                int seg = _ram[ivtAddr + 2] | (_ram[ivtAddr + 3] << 8);
                return (seg, off);
            }
        }

        /// <summary>
        /// Sets an interrupt vector via INT 21h AH=25h. When INT 09h is replaced with a custom
        /// POKEd machine-code keyboard handler (like DEBUILD.BAS GetKey%), automatically mirrors
        /// live IBM XT/AT scancode press/release state into the handler's 129-byte key table at DS:0..128.
        /// </summary>
        public void SetInterruptVector(byte intNum, int segment, int offset)
        {
            lock (_lock)
            {
                SetInterruptVectorLocked(intNum, segment, offset);

                if (intNum == 0x09)
                {
                    int seg16 = segment & 0xFFFF;
                    if (seg16 == 0xF000 || seg16 == 0)
                    {
                        _customIsr9Segment = 0;
                    }
                    else
                    {
                        _customIsr9Segment = seg16;
                        _hasRawIsr9 = false;
                        // Sync current live scancode matrix into DS:0..128
                        for (int sc = 0; sc <= 128; sc++)
                        {
                            _ram[ToPhysicalAddress(_customIsr9Segment, sc)] = _scanCodesDown[sc];
                        }
                    }
                }
            }
        }

        /// <summary>Allocates conventional RAM paragraphs for INT 21h AH=48h.</summary>
        public bool AllocateDosParagraphs(int paragraphs, out int allocatedSegment)
        {
            lock (_lock)
            {
                int paras = Math.Max(1, paragraphs);
                if (_nextDosSegment + paras >= 0x8C00)
                {
                    allocatedSegment = 0;
                    return false;
                }
                allocatedSegment = _nextDosSegment;
                _dosAllocations[allocatedSegment] = paras;
                _nextDosSegment += paras + 1;
                return true;
            }
        }

        /// <summary>Releases a DOS memory block allocated via INT 21h AH=48h (INT 21h AH=49h).</summary>
        public bool FreeDosSegment(int segment)
        {
            lock (_lock)
            {
                int seg16 = segment & 0xFFFF;
                if (_customIsr9Segment == seg16) _customIsr9Segment = 0;
                return _dosAllocations.Remove(seg16);
            }
        }

        /// <summary>Updates IBM XT/AT Set-1 keyboard scancode state (and mirrors into custom ISR 9 table if installed).</summary>
        public void SetKeyScanCode(int scanCode, bool isDown)
        {
            if (scanCode < 0 || scanCode > 128) return;
            lock (_lock)
            {
                byte state = isDown ? (byte)1 : (byte)0;
                _scanCodesDown[scanCode] = state;
                _lastScanCodeByte = isDown ? (byte)scanCode : (byte)(scanCode | 0x80);
                if (_lastSeenIsr9Vector != -1 && _irq1Queue.Count < 64) { _irq1Queue.Enqueue(_lastScanCodeByte); _irq1Pending = true; }
                if (_customIsr9Segment != 0)
                {
                    _ram[ToPhysicalAddress(_customIsr9Segment, scanCode)] = state;
                }
            }
        }

        public bool IsScanCodeDown(int scanCode)
        {
            if (scanCode < 0 || scanCode > 128) return false;
            lock (_lock) return _scanCodesDown[scanCode] != 0;
        }

        /// <summary>Maps a DOM / browser key name to its authentic IBM PC Set-1 hardware scancode (1..127).</summary>
        public static int MapKeyToScanCode(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            return key switch
            {
                "Escape" or "Esc" => 0x01,
                "1" or "!" => 0x02,
                "2" or "@" => 0x03,
                "3" or "#" => 0x04,
                "4" or "$" => 0x05,
                "5" or "%" => 0x06,
                "6" or "^" => 0x07,
                "7" or "&" => 0x08,
                "8" or "*" => 0x09,
                "9" or "(" => 0x0A,
                "0" or ")" => 0x0B,
                "-" or "_" => 0x0C,
                "=" or "+" => 0x0D,
                "Backspace" => 0x0E,
                "Tab" => 0x0F,
                "q" or "Q" => 0x10,
                "w" or "W" => 0x11,
                "e" or "E" => 0x12,
                "r" or "R" => 0x13,
                "t" or "T" => 0x14,
                "y" or "Y" => 0x15,
                "u" or "U" => 0x16,
                "i" or "I" => 0x17,
                "o" or "O" => 0x18,
                "p" or "P" => 0x19,
                "[" or "{" => 0x1A,
                "]" or "}" => 0x1B,
                "Enter" or "Return" => 0x1C,
                "Control" => 0x1D,
                "a" or "A" => 0x1E,
                "s" or "S" => 0x1F,
                "d" or "D" => 0x20,
                "f" or "F" => 0x21,
                "g" or "G" => 0x22,
                "h" or "H" => 0x23,
                "j" or "J" => 0x24,
                "k" or "K" => 0x25,
                "l" or "L" => 0x26,
                ";" or ":" => 0x27,
                "'" or "\"" => 0x28,
                "`" or "~" => 0x29,
                "Shift" => 0x2A,
                "\\" or "|" => 0x2B,
                "z" or "Z" => 0x2C,
                "x" or "X" => 0x2D,
                "c" or "C" => 0x2E,
                "v" or "V" => 0x2F,
                "b" or "B" => 0x30,
                "n" or "N" => 0x31,
                "m" or "M" => 0x32,
                "," or "<" => 0x33,
                "." or ">" => 0x34,
                "/" or "?" => 0x35,
                "Alt" => 0x38,
                " " or "Spacebar" => 0x39,
                "F1" => 0x3B,
                "F2" => 0x3C,
                "F3" => 0x3D,
                "F4" => 0x3E,
                "F5" => 0x3F,
                "F6" => 0x40,
                "F7" => 0x41,
                "F8" => 0x42,
                "F9" => 0x43,
                "F10" => 0x44,
                "Home" => 0x47,
                "ArrowUp" or "Up" => 0x48,
                "PageUp" => 0x49,
                "ArrowLeft" or "Left" => 0x4B,
                "ArrowRight" or "Right" => 0x4D,
                "End" => 0x4F,
                "ArrowDown" or "Down" => 0x50,
                "PageDown" => 0x51,
                "Insert" or "Ins" => 0x52,
                "Delete" or "Del" => 0x53,
                _ => 0
            };
        }

        private void WriteWordLocked(int physAddr, int word)
        {
            _ram[physAddr & 0xFFFFF] = (byte)(word & 0xFF);
            _ram[(physAddr + 1) & 0xFFFFF] = (byte)((word >> 8) & 0xFF);
        }

        public static int ToPhysicalAddress(int segment, int offset) =>
            (((segment & 0xFFFF) << 4) + (offset & 0xFFFF)) & 0xFFFFF;

        public static byte MapQBasicScreenToBiosMode(int screenMode) => screenMode switch
        {
            0 => 0x03,  // 80x25 16-color text
            1 => 0x04,  // 320x200 4-color CGA
            2 => 0x06,  // 640x200 2-color CGA
            3 => 0x07,  // Hercules monochrome
            4 => 0x06,  // Olivetti 640x400
            7 => 0x0D,  // 320x200 16-color EGA/VGA (13)
            8 => 0x0E,  // 640x200 16-color EGA/VGA (14)
            9 => 0x10,  // 640x350 16-color EGA/VGA (16)
            10 => 0x0F, // 640x350 monochrome EGA (15)
            11 => 0x11, // 640x480 2-color VGA (17)
            12 => 0x12, // 640x480 16-color VGA (18)
            13 => 0x13, // 320x200 256-color VGA (19)
            _ => 0x03
        };

        public static uint CurrentBiosTimerTicks() =>
            (uint)(DateTime.Now.TimeOfDay.TotalSeconds * 18.2064819336);

        private static ushort CurrentPitChannel0Count()
        {
            // Fractional position within the current 18.2065 Hz tick (counts down 0xFFFF -> 0x0000 at 1.193182 MHz)
            double exactTicks = DateTime.Now.TimeOfDay.TotalSeconds * 18.2064819336;
            double frac = exactTicks - Math.Floor(exactTicks);
            int down = (int)(65535.0 * (1.0 - frac));
            return (ushort)Math.Clamp(down, 0, 65535);
        }

        public byte ReadByte(int segment, int offset, IQBasicHost host)
        {
            int phys = ToPhysicalAddress(segment, offset);

            // Dynamic BIOS Data Area (0040:0000 - 0040:00FF == 0000:0400 - 0000:04FF)
            if (phys >= 0x00400 && phys <= 0x004FF)
            {
                if (TryReadDynamicBiosByte(phys, host, out byte biosVal))
                    return biosVal;
            }

            if (VirtualEms.IsFrameAddress(phys)) return Ems.Read(phys);

            // VGA Graphics Video RAM (A000:0000 - A000:FFFF)
            if (phys >= 0xA0000 && phys <= 0xAFFFF && host?.Screen != null)
            {
                var bytes = host.Screen.ReadVideoMemory(phys - 0xA0000, 1);
                return bytes.Length > 0 ? bytes[0] : (byte)0;
            }

            // Color Text Video RAM (B800:0000 - B800:7FFF)
            if (phys >= 0xB8000 && phys <= 0xBFFFF && host?.Screen != null)
            {
                return host.Screen.ReadTextMemoryByte(phys - 0xB8000);
            }

            return _ram[phys];
        }

        public void WriteByte(int segment, int offset, byte value, IQBasicHost host)
        {
            int phys = ToPhysicalAddress(segment, offset);

            // Fast path for plain conventional RAM above BIOS Data Area (e.g. DGROUP 0x50000, stack 0x8F000)
            if (phys >= 0x00500 && phys < 0xA0000)
            {
                _ram[phys] = value;
                return;
            }

            // BIOS Keyboard Status Flags Byte 1 (0040:0017 / 0000:0417) — e.g. DEFSG_EX.BAS CapsLock toggle!
            if (phys == 0x00417)
            {
                lock (_lock)
                {
                    _keyboardLockFlags = (byte)(value & 0xF0);
                    _ram[phys] = value;
                }
                return;
            }

            if (VirtualEms.IsFrameAddress(phys)) { Ems.Write(phys, value); return; }

            // VGA Graphics Video RAM (A000:0000 - A000:FFFF)
            if (phys >= 0xA0000 && phys <= 0xAFFFF && host?.Screen != null)
            {
                host.Screen.WriteVideoMemoryByte(phys - 0xA0000, value);
                return;
            }

            // Color Text Video RAM (B800:0000 - B800:7FFF)
            if (phys >= 0xB8000 && phys <= 0xBFFFF && host?.Screen != null)
            {
                host.Screen.WriteTextMemoryByte(phys - 0xB8000, value);
                return;
            }

            _ram[phys] = value;
            if (phys >= 0x00024 && phys <= 0x00027)
            {
                lock (_lock)
                {
                    var (s9, o9) = GetInterruptVectorUnlocked(0x09);
                    bool hasRaw = s9 != 0 && s9 != 0xF000 && _customIsr9Segment == 0;
                    _hasRawIsr9 = hasRaw;
                    if (hasRaw)
                    {
                        int key = (s9 << 16) | o9;
                        // Trigger IRQ1 once the segment high byte completes the vector write so PumpIrq
                        // latches _lastSeenIsr9Vector and delivers any already-held keys.
                        if (phys == 0x00027 && key != _lastSeenIsr9Vector) _irq1Pending = true;
                    }
                    else
                    {
                        _lastSeenIsr9Vector = -1;
                        _irq1Queue.Clear();
                        _irq1Pending = false;
                    }
                }
            }
        }

        /// <summary>
        /// Emulates IBM PC hardware I/O ports for QBasic OUT statements:
        /// - Port 0043h: 8253/8254 PIT Mode/Command (latches channel 0 countdown for DEBUILD.BAS GetPIT&amp;)
        /// - Port 03C8h/03C9h: VGA DAC Palette Write Index &amp; 6-bit RGB data (3DEXP2.BAS)
        /// </summary>
        public void HandleOutPort(int port, byte value, VirtualScreenBuffer screen)
        {
            if (Audio.OutPort(port, value)) return;
            lock (_lock)
            {
                if (port == 0x43)
                {
                    // Latch PIT channel 0 counter (command bits 7..6 == 00 -> channel 0)
                    _pitLatchedCount = CurrentPitChannel0Count();
                    _pitReadHighByte = false;
                    return;
                }

                if (screen == null) return;
                if (port == 0x3C7)
                {
                    _dacReadIndex = value;
                    _dacReadComponent = 0;
                }
                else if (port == 0x3C8)
                {
                    _dacWriteIndex = value;
                    _dacComponent = 0;
                }
                else if (port == 0x3C9)
                {
                    byte scaled = (byte)Math.Min(255, (value & 0x3F) * 4);
                    if (_dacComponent == 0)
                    {
                        _dacR = scaled;
                        _dacComponent = 1;
                    }
                    else if (_dacComponent == 1)
                    {
                        _dacG = scaled;
                        _dacComponent = 2;
                    }
                    else
                    {
                        screen.SetPaletteColor(_dacWriteIndex, _dacR, _dacG, scaled);
                        _dacWriteIndex = (_dacWriteIndex + 1) & 0xFF;
                        _dacComponent = 0;
                    }
                }
            }
        }

        /// <summary>
        /// Emulates IBM PC hardware I/O port reads for QBasic INP(port):
        /// - Port 0040h: 8253/8254 PIT Channel 0 counter (alternating low byte / high byte)
        /// - Port 0060h: 8042 Keyboard Controller scancode byte
        /// - Port 03C9h: VGA DAC Palette RGB read data (6-bit R, G, B cycling after OUT &amp;H3C7)
        /// - Port 03DAh: VGA Input Status Register 1 (VSync / HSync toggle)
        /// </summary>
        public byte HandleInPort(int port, IQBasicHost host)
        {
            var audioIn = Audio.InPort(port);
            if (audioIn.Handled) return audioIn.Value;
            lock (_lock)
            {
                if (port == 0x40)
                {
                    if (!_pitReadHighByte)
                    {
                        _pitReadHighByte = true;
                        return (byte)(_pitLatchedCount & 0xFF);
                    }
                    _pitReadHighByte = false;
                    return (byte)((_pitLatchedCount >> 8) & 0xFF);
                }

                if (port == 0x60)
                {
                    return _lastScanCodeByte;
                }

                if (port == 0x3C9 && host?.Screen != null)
                {
                    var (r, g, b) = host.Screen.GetPaletteColor(_dacReadIndex);
                    byte val = _dacReadComponent switch
                    {
                        0 => (byte)(r >> 2),
                        1 => (byte)(g >> 2),
                        _ => (byte)(b >> 2)
                    };
                    if (_dacReadComponent == 2)
                    {
                        _dacReadIndex = (_dacReadIndex + 1) & 0xFF;
                        _dacReadComponent = 0;
                    }
                    else
                    {
                        _dacReadComponent++;
                    }
                    return val;
                }

                if (port == 0x3DA)
                {
                    _vgaStatusToggle ^= 0x09;
                    return _vgaStatusToggle;
                }

                if (port == 0x201)
                {
                    // IBM PC Game Port with no joystick connected (buttons active-low = 1, axis bits stay 1 -> timeout)
                    return 0xFF;
                }

                return 0;
            }
        }

        private bool TryReadDynamicBiosByte(int phys, IQBasicHost host, out byte val)
        {
            var screen = host?.Screen;
            var fs = host?.FileSystem;
            var cfg = host?.Config;

            switch (phys)
            {
                case 0x00410: // Equipment list low byte (floppy + color 80x25 VGA)
                    val = 0x21;
                    return true;
                case 0x00411: // Equipment list high byte (1 serial, 1 parallel)
                    val = 0x42;
                    return true;
                case 0x00413: // Base conventional memory size in KB (640 = 0x0280)
                    val = 0x80;
                    return true;
                case 0x00414:
                    val = 0x02;
                    return true;
                case 0x00417: // Keyboard status flags byte 1 (lock bits + live Shift/Ctrl/Alt)
                    lock (_lock)
                    {
                        int hostMods = (host?.KeyboardShiftStatus ?? 0) & 0x0F;
                        val = (byte)((_keyboardLockFlags & 0xF0) | hostMods);
                    }
                    return true;
                case 0x00418: // Keyboard status flags byte 2
                    val = _ram[phys];
                    return true;
                case 0x00449: // Current BIOS video mode (e.g. 0x13 = 19 for SCREEN 13)
                    val = MapQBasicScreenToBiosMode(screen?.ScreenModeNumber ?? 0);
                    return true;
                case 0x0044A: // Screen columns low byte (40 or 80)
                    val = (byte)((screen?.Columns ?? 80) & 0xFF);
                    return true;
                case 0x0044B:
                    val = (byte)(((screen?.Columns ?? 80) >> 8) & 0xFF);
                    return true;
                case 0x0044C: // Video page size in bytes
                {
                    int bpp = screen?.CalculateBytesPerPage() ?? 4000;
                    val = (byte)(bpp & 0xFF);
                    return true;
                }
                case 0x0044D:
                {
                    int bpp = screen?.CalculateBytesPerPage() ?? 4000;
                    val = (byte)((bpp >> 8) & 0xFF);
                    return true;
                }
                case 0x0044E: // Active visual page offset in VRAM
                {
                    int pgOff = (screen?.VisualPage ?? 0) * (screen?.CalculateBytesPerPage() ?? 4000);
                    val = (byte)(pgOff & 0xFF);
                    return true;
                }
                case 0x0044F:
                {
                    int pgOff = (screen?.VisualPage ?? 0) * (screen?.CalculateBytesPerPage() ?? 4000);
                    val = (byte)((pgOff >> 8) & 0xFF);
                    return true;
                }
                case 0x00450: // Cursor column (0-based) on page 0
                    val = (byte)Math.Clamp((screen?.CursorCol ?? 1) - 1, 0, 255);
                    return true;
                case 0x00451: // Cursor row (0-based) on page 0
                    val = (byte)Math.Clamp((screen?.CursorRow ?? 1) - 1, 0, 255);
                    return true;
                case 0x00462: // Currently displayed VisualPage
                    val = (byte)(screen?.VisualPage ?? 0);
                    return true;
                case 0x00463: // CRT Controller base I/O port (03D4h color, 03B4h mono)
                {
                    bool mono = cfg?.ActiveMonitor?.Id is MonitorProfileId.HerculesGreen or MonitorProfileId.MdaAmber;
                    val = mono ? (byte)0xB4 : (byte)0xD4;
                    return true;
                }
                case 0x00464:
                    val = 0x03;
                    return true;
                case 0x0046C: // System timer tick counter (18.2 Hz since midnight, 32-bit LE)
                case 0x0046D:
                case 0x0046E:
                case 0x0046F:
                {
                    uint ticks = CurrentBiosTimerTicks();
                    int shift = (phys - 0x0046C) * 8;
                    val = (byte)((ticks >> shift) & 0xFF);
                    return true;
                }
                case 0x00470: // Midnight rollover flag
                    val = 0;
                    return true;
                case 0x00475: // Number of fixed hard disk drives mounted in Virtual DOS
                {
                    int hddCount = fs?.GetDrives().Count(d => d.DriveType == VirtualDriveType.HardDisk) ?? 1;
                    val = (byte)Math.Clamp(hddCount, 0, 255);
                    return true;
                }
                case 0x00484: // Text rows on screen minus 1 (e.g. 24 for 25 rows)
                    val = (byte)Math.Clamp((screen?.Rows ?? 25) - 1, 0, 255);
                    return true;
                case 0x00485: // Character height in scanlines
                    val = (byte)(screen?.CharCellPixelHeight ?? 16);
                    return true;
                case 0x00486:
                    val = 0;
                    return true;
                default:
                    val = 0;
                    return false;
            }
        }

        /// <summary>
        /// Dictionary of well-known IBM PC BIOS Data Area, MS-DOS, Video RAM, ROM, and VGA I/O port addresses.
        /// Used both in the Web Studio's Memory &amp; Variables dictionary and interactive BAS address tooltips.
        /// </summary>
        public static readonly IReadOnlyList<BiosAddressEntry> KnownAddresses = new List<BiosAddressEntry>
        {
            new() { SegmentOffset = "0040:0010", PhysicalAddress = 0x00410, Segment = 0x0040, Offset = 0x0010, ByteLength = 2, Name = "Installed Hardware / Equipment Word", Category = "BIOS Hardware", Summary = "Bitfield listing installed PC hardware (floppy drives, initial video mode, serial/parallel ports, math coprocessor).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H10)" },
            new() { SegmentOffset = "0040:0013", PhysicalAddress = 0x00413, Segment = 0x0040, Offset = 0x0013, ByteLength = 2, Name = "Base Conventional RAM Size (KB)", Category = "BIOS Hardware", Summary = "16-bit integer reporting total base conventional memory in kilobytes (typically 640 KB = 0x0280).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H13) + 256 * PEEK(&H14)" },
            new() { SegmentOffset = "0040:0017", PhysicalAddress = 0x00417, Segment = 0x0040, Offset = 0x0017, ByteLength = 1, Name = "Keyboard Shift & Lock Flags (0417h)", Category = "BIOS Keyboard", Summary = "Live keyboard modifier & lock bits: bit 0=RShift, 1=LShift, 2=Ctrl, 3=Alt, 4=ScrollLock, 5=NumLock, 6=CapsLock (&H40), 7=Insert. Writable via POKE to toggle Caps Lock!", QBasicExample = "DEF SEG = 0 : POKE &H0417, PEEK(&H0417) OR &H40" },
            new() { SegmentOffset = "0040:0049", PhysicalAddress = 0x00449, Segment = 0x0040, Offset = 0x0049, ByteLength = 1, Name = "Current BIOS Video Mode", Category = "BIOS Video", Summary = "Active IBM BIOS INT 10h video mode number: 03h=SCREEN 0 (80x25 text), 0Dh=SCREEN 7 (320x200x16), 12h=SCREEN 12 (640x480x16), 13h (19)=SCREEN 13 (320x200x256).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H49)" },
            new() { SegmentOffset = "0040:004A", PhysicalAddress = 0x0044A, Segment = 0x0040, Offset = 0x004A, ByteLength = 2, Name = "Screen Text Columns", Category = "BIOS Video", Summary = "Number of text columns in the active display mode (80 in SCREEN 0/12, 40 in SCREEN 7/13).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H4A)" },
            new() { SegmentOffset = "0040:004C", PhysicalAddress = 0x0044C, Segment = 0x0040, Offset = 0x004C, ByteLength = 2, Name = "Video Page Size (Bytes)", Category = "BIOS Video", Summary = "Size in bytes of a single display page in Video RAM (e.g. 4,000 B in SCREEN 0, 32,000 B in SCREEN 7).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H4C) + 256 * PEEK(&H4D)" },
            new() { SegmentOffset = "0040:0050", PhysicalAddress = 0x00450, Segment = 0x0040, Offset = 0x0050, ByteLength = 2, Name = "Cursor Position (Col, Row)", Category = "BIOS Video", Summary = "0-based hardware text cursor coordinates for Page 0: low byte = column, high byte (0040:0051) = row.", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H50), PEEK(&H51)" },
            new() { SegmentOffset = "0040:0062", PhysicalAddress = 0x00462, Segment = 0x0040, Offset = 0x0062, ByteLength = 1, Name = "Active Display (Visual) Page", Category = "BIOS Video", Summary = "Currently displayed hardware video page number (VisualPage, 0..7 in SCREEN 7).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H62)" },
            new() { SegmentOffset = "0040:0063", PhysicalAddress = 0x00463, Segment = 0x0040, Offset = 0x0063, ByteLength = 2, Name = "CRT Controller Base I/O Port", Category = "BIOS Video", Summary = "Base port of the 6845/VGA CRT controller: 03D4h for color CGA/EGA/VGA adapters, 03B4h for monochrome MDA/Hercules.", QBasicExample = "DEF SEG = &H40 : PRINT HEX$(PEEK(&H63) + 256 * PEEK(&H64))" },
            new() { SegmentOffset = "0040:006C", PhysicalAddress = 0x0046C, Segment = 0x0040, Offset = 0x006C, ByteLength = 4, Name = "BIOS 18.2 Hz System Timer Ticks", Category = "BIOS Timer", Summary = "32-bit tick counter incremented 18.2065 times/sec by IRQ 0 since midnight. Used by QBasic games & 3D demos (like 3DEXP2.BAS) for high-speed frame-rate timing.", QBasicExample = "DEF SEG = &H40 : StartTime = PEEK(&H6C)" },
            new() { SegmentOffset = "0040:0075", PhysicalAddress = 0x00475, Segment = 0x0040, Offset = 0x0075, ByteLength = 1, Name = "Number of Hard Disk Drives", Category = "BIOS Hardware", Summary = "Count of fixed hard disks detected by BIOS INT 13h (reflects Hard Disk drives mounted in Virtual DOS).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H75)" },
            new() { SegmentOffset = "0040:0084", PhysicalAddress = 0x00484, Segment = 0x0040, Offset = 0x0084, ByteLength = 1, Name = "Screen Text Rows Minus 1", Category = "BIOS Video", Summary = "Number of visible character rows minus 1 (24 for 25-row modes, 29 for 30-row SCREEN 12).", QBasicExample = "DEF SEG = &H40 : PRINT PEEK(&H84) + 1" },
            new() { SegmentOffset = "0040:00A8", PhysicalAddress = 0x004A8, Segment = 0x0040, Offset = 0x00A8, ByteLength = 4, Name = "VGA Video Save Pointer Table", Category = "BIOS Video", Summary = "Far pointer (offset:segment) to the VGA BIOS Save Pointer Table in C000h ROM (chaining to Video Parameter, DCC, and Palette Profile tables — inspected by T2.BAS).", QBasicExample = "DEF SEG = &H40 : off = PEEK(&HA8) + 256 * PEEK(&HA9)" },
            new() { SegmentOffset = "A000:0000", PhysicalAddress = 0xA0000, Segment = 0xA000, Offset = 0x0000, ByteLength = 64000, Name = "VGA Graphics Framebuffer (A000h)", Category = "Video RAM", Summary = "64 KB graphics video memory window for EGA/VGA modes (SCREEN 7–13). Used with DEF SEG = &HA000 for direct pixel POKE/PEEK and full-screen BSAVE/BLOAD.", QBasicExample = "DEF SEG = &HA000 : BLOAD \"TITLE.P13\", 0" },
            new() { SegmentOffset = "B800:0000", PhysicalAddress = 0xB8000, Segment = 0xB800, Offset = 0x0000, ByteLength = 4000, Name = "Color Text-Mode Video RAM (B800h)", Category = "Video RAM", Summary = "CGA/EGA/VGA text framebuffer (SCREEN 0): 2 bytes per cell (even byte = CP437 character, odd byte = color/blink attribute).", QBasicExample = "DEF SEG = &HB800 : POKE 0, 65 : POKE 1, 14" },
            new() { SegmentOffset = "C000:0000", PhysicalAddress = 0xC0000, Segment = 0xC000, Offset = 0x0000, ByteLength = 32768, Name = "VGA Video BIOS Option ROM", Category = "VGA/System ROM", Summary = "Starts with signature 55h AAh; holds VGA hardware initialization code, bitmap fonts, and Save Pointer Tables.", QBasicExample = "DEF SEG = &HC000 : PRINT HEX$(PEEK(0)); HEX$(PEEK(1))" },
            new() { SegmentOffset = "F000:FFF5", PhysicalAddress = 0xFFFF5, Segment = 0xF000, Offset = 0xFFF5, ByteLength = 8, Name = "IBM System BIOS Release Date", Category = "VGA/System ROM", Summary = "8-byte ASCII BIOS ROM build date (MM/DD/YY) stored near the top of the 1 MB real-mode address space.", QBasicExample = "DEF SEG = &HF000 : FOR i=0 TO 7: PRINT CHR$(PEEK(&HFFF5+i));: NEXT" },
            new() { SegmentOffset = "PORT 0040h", PhysicalAddress = 0x0040, Segment = 0, Offset = 0x0040, ByteLength = 1, Name = "8253/8254 PIT Channel 0 Counter", Category = "Hardware I/O Port", Summary = "Reads alternating low/high bytes of the latched 1.193 MHz system timer countdown (used by DEBUILD.BAS GetPIT& for sub-millisecond timing).", QBasicExample = "OUT &H43, &H4 : lo% = INP(&H40) : hi% = &HFF - INP(&H40)", IsIoPort = true },
            new() { SegmentOffset = "PORT 0043h", PhysicalAddress = 0x0043, Segment = 0, Offset = 0x0043, ByteLength = 1, Name = "8253/8254 PIT Mode/Command Port", Category = "Hardware I/O Port", Summary = "Latches or configures IBM PC Programmable Interval Timer channels. Writing &H04 latches Channel 0 for reading via INP(&H40).", QBasicExample = "OUT &H43, &H4 ' Latch PIT channel 0", IsIoPort = true },
            new() { SegmentOffset = "PORT 0060h", PhysicalAddress = 0x0060, Segment = 0, Offset = 0x0060, ByteLength = 1, Name = "8042 Keyboard Scancode Data Port", Category = "Hardware I/O Port", Summary = "Hardware port returning IBM PC Set-1 keyboard make/break scancodes (bit 7 = 1 on key release); read by custom ISR 9 handlers.", QBasicExample = "scan% = INP(&H60)", IsIoPort = true },
            new() { SegmentOffset = "PORT 03C8h", PhysicalAddress = 0x03C8, Segment = 0, Offset = 0x03C8, ByteLength = 1, Name = "VGA DAC Palette Write Index", Category = "Hardware I/O Port", Summary = "Hardware I/O port selecting which VGA palette register (0–255) will be written by the next three OUT &H3C9 calls (R, G, B).", QBasicExample = "OUT &H3C8, colorIdx : OUT &H3C9, r : OUT &H3C9, g : OUT &H3C9, b", IsIoPort = true },
            new() { SegmentOffset = "PORT 03C9h", PhysicalAddress = 0x03C9, Segment = 0, Offset = 0x03C9, ByteLength = 1, Name = "VGA DAC Palette RGB Data Port", Category = "Hardware I/O Port", Summary = "Receives sequential 6-bit (0–63) Red, Green, Blue color components for the VGA palette index selected via port 03C8h.", QBasicExample = "OUT &H3C9, 63 ' Max intensity (6-bit DAC)", IsIoPort = true },
            new() { SegmentOffset = "PORT 03DAh", PhysicalAddress = 0x03DA, Segment = 0, Offset = 0x03DA, ByteLength = 1, Name = "VGA Input Status Register 1 (VSync)", Category = "Hardware I/O Port", Summary = "Bit 3 (mask 8) signals vertical retrace. QBasic demos call WAIT &H3DA, 8 to sync frame drawing to monitor VSync.", QBasicExample = "WAIT &H3DA, 8 ' Wait for vertical retrace", IsIoPort = true }
        };

        /// <summary>
        /// Looks up a known BIOS / MS-DOS / VGA memory address or I/O port given a numeric token
        /// and optional active DEF SEG segment from the surrounding BAS lines.
        /// </summary>
        public static BiosAddressEntry LookupKnownAddress(int value, int? activeSegment = null)
        {
            // 1. Direct segment matches (&HA000, &HB800, &HC000)
            if (value == 0xA000) return KnownAddresses.FirstOrDefault(e => e.PhysicalAddress == 0xA0000);
            if (value == 0xB800) return KnownAddresses.FirstOrDefault(e => e.PhysicalAddress == 0xB8000);
            if (value == 0xC000) return KnownAddresses.FirstOrDefault(e => e.PhysicalAddress == 0xC0000);

            // 2. Hardware I/O port matches (&H43, &H60, &H3C7, &H3C8, &H3C9, &H3DA)
            if (value == 0x0043) return KnownAddresses.FirstOrDefault(e => e.IsIoPort && e.Offset == 0x0043);
            if (value == 0x0060) return KnownAddresses.FirstOrDefault(e => e.IsIoPort && e.Offset == 0x0060);
            if (value == 0x03C7 || value == 0x03C8) return KnownAddresses.FirstOrDefault(e => e.IsIoPort && e.Offset == 0x03C8);
            if (value == 0x03C9) return KnownAddresses.FirstOrDefault(e => e.IsIoPort && e.Offset == 0x03C9);
            if (value == 0x03DA) return KnownAddresses.FirstOrDefault(e => e.IsIoPort && e.Offset == 0x03DA);

            // 3. Exact physical address using activeSegment (e.g., DEF SEG = &H40 + PEEK(&H49) -> 0x00449, or DEF SEG = 0 + PEEK(&H0417) -> 0x00417)
            if (activeSegment.HasValue)
            {
                int phys = ToPhysicalAddress(activeSegment.Value, value);
                var byPhys = KnownAddresses.FirstOrDefault(e => !e.IsIoPort && phys >= e.PhysicalAddress && phys < e.PhysicalAddress + Math.Min(e.ByteLength, 8));
                if (byPhys != null) return byPhys;
            }

            // 4. Direct match against 0000:04xx physical BIOS Data Area addresses (e.g. &H0417, &H0449, &H046C, &H0475, &H04A8)
            if (value >= 0x0400 && value <= 0x04FF)
            {
                var directBda = KnownAddresses.FirstOrDefault(e => !e.IsIoPort && value >= e.PhysicalAddress && value < e.PhysicalAddress + Math.Min(e.ByteLength, 8));
                if (directBda != null) return directBda;
            }

            // 5. Offset match within BIOS Data Area (0040:xxxx) if value matches a distinctive BDA offset
            var byOffset = KnownAddresses.FirstOrDefault(e => !e.IsIoPort && e.Segment == 0x0040 && e.Offset == value);
            if (byOffset != null) return byOffset;

            return null;
        }

        public List<BiosAddressLiveSnapshot> CaptureKnownAddressSnapshots(IQBasicHost host)
        {
            var list = new List<BiosAddressLiveSnapshot>(KnownAddresses.Count);
            foreach (var entry in KnownAddresses)
            {
                list.Add(CaptureSingleSnapshot(entry, host));
            }
            return list;
        }

        public BiosAddressLiveSnapshot CaptureSingleSnapshot(BiosAddressEntry entry, IQBasicHost host)
        {
            if (entry == null) return null;
            if (entry.IsIoPort)
            {
                string portDecoded = entry.Offset switch
                {
                    0x0040 => $"PIT Ch0 = 0x{CurrentPitChannel0Count():X4}",
                    0x0043 => $"Latched = 0x{_pitLatchedCount:X4}",
                    0x0060 => $"Last Scancode = 0x{_lastScanCodeByte:X2}" + (_customIsr9Segment != 0 ? $" (ISR9 @{_customIsr9Segment:X4}h)" : ""),
                    0x03C8 => $"DAC Write Index = {_dacWriteIndex}",
                    0x03C9 => $"Last RGB = ({_dacR}, {_dacG}, ...)",
                    0x03DA => "VSync Active (bit 3)",
                    _ => "I/O Port"
                };
                return new BiosAddressLiveSnapshot { Entry = entry, LiveHex = $"&H{entry.Offset:X3}", LiveDecoded = portDecoded };
            }

            if (entry.PhysicalAddress == 0x00417)
            {
                byte b = ReadByte(0x0040, 0x0017, host);
                var flags = new List<string>();
                if ((b & 0x40) != 0) flags.Add("CapsLock");
                if ((b & 0x20) != 0) flags.Add("NumLock");
                if ((b & 0x10) != 0) flags.Add("ScrollLock");
                if ((b & 0x08) != 0) flags.Add("Alt");
                if ((b & 0x04) != 0) flags.Add("Ctrl");
                if ((b & 0x03) != 0) flags.Add("Shift");
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"0x{b:X2} ({b})",
                    LiveDecoded = flags.Count > 0 ? string.Join(" + ", flags) : "No modifiers/locks active"
                };
            }

            if (entry.PhysicalAddress == 0x00449)
            {
                byte b = ReadByte(0x0040, 0x0049, host);
                int scr = host?.Screen?.ScreenModeNumber ?? 0;
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"0x{b:X2} ({b})",
                    LiveDecoded = $"SCREEN {scr} ({host?.Screen?.ModeSpec?.ModeLabel ?? "Text"})"
                };
            }

            if (entry.PhysicalAddress == 0x0046C)
            {
                uint ticks = CurrentBiosTimerTicks();
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"0x{ticks:X8}",
                    LiveDecoded = $"{ticks:N0} ticks (low byte = {ticks & 0xFF}, 18.2 Hz)"
                };
            }

            if (entry.PhysicalAddress == 0x00475)
            {
                byte b = ReadByte(0x0040, 0x0075, host);
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"0x{b:X2} ({b})",
                    LiveDecoded = $"{b} hard disk drive{(b == 1 ? "" : "s")} mounted"
                };
            }

            if (entry.PhysicalAddress == 0x004A8)
            {
                int off = ReadByte(0x0040, 0x00A8, host) | (ReadByte(0x0040, 0x00A9, host) << 8);
                int seg = ReadByte(0x0040, 0x00AA, host) | (ReadByte(0x0040, 0x00AB, host) << 8);
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"{seg:X4}:{off:X4}",
                    LiveDecoded = $"VGA Save Table at {seg:X4}:{off:X4}"
                };
            }

            if (entry.PhysicalAddress == 0xFFFF5)
            {
                var sb = new StringBuilder(8);
                for (int i = 0; i < 8; i++) sb.Append((char)ReadByte(0xF000, 0xFFF5 + i, host));
                return new BiosAddressLiveSnapshot
                {
                    Entry = entry,
                    LiveHex = $"\"{sb}\"",
                    LiveDecoded = $"IBM PC/AT BIOS Date {sb}"
                };
            }

            if (entry.ByteLength == 2)
            {
                int w = ReadByte(entry.Segment, entry.Offset, host) | (ReadByte(entry.Segment, entry.Offset + 1, host) << 8);
                string decoded = entry.PhysicalAddress switch
                {
                    0x00413 => $"{w} KB conventional RAM",
                    0x0044A => $"{w} columns",
                    0x0044C => $"{w:N0} bytes/page",
                    0x00450 => $"Col {(w & 0xFF) + 1}, Row {((w >> 8) & 0xFF) + 1}",
                    0x00463 => $"Port 0x{w:X4}",
                    _ => $"{w}"
                };
                return new BiosAddressLiveSnapshot { Entry = entry, LiveHex = $"0x{w:X4}", LiveDecoded = decoded };
            }

            byte b0 = ReadByte(entry.Segment, entry.Offset, host);
            string dec = entry.PhysicalAddress switch
            {
                0x00462 => $"Visual Page {b0}",
                0x00484 => $"{b0 + 1} text rows",
                0xA0000 => $"Pixel(0,0) = color {b0}",
                0xB8000 => $"Cell(1,1) = '{Cp437.ByteToUnicode(b0)}' (0x{b0:X2})",
                0xC0000 => $"ROM Sig 0x{b0:X2}{ReadByte(0xC000, 1, host):X2}",
                _ => $"{b0}"
            };
            return new BiosAddressLiveSnapshot { Entry = entry, LiveHex = $"0x{b0:X2}", LiveDecoded = dec };
        }
    }
}
