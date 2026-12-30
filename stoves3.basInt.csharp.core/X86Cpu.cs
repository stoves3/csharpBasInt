using System;
using System.Runtime.CompilerServices;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// Compact 16-bit real-mode x86 (8086 + common 80186 additions) interpreter. It executes the hand-assembled
    /// machine-code snippets QuickBASIC programs hand to <c>CALL ABSOLUTE</c> (blitters, EMS wrappers, DOS/driver
    /// thunks, custom keyboard ISRs...). All memory, I/O ports and software interrupts are routed through host delegates
    /// so the surrounding virtual PC (VGA VRAM, DOS services, EMS, SBMIDI...) stays authoritative.
    /// </summary>
    public sealed class X86Cpu
    {
        public const int FlagCF = 0x0001, FlagPF = 0x0004, FlagAF = 0x0010, FlagZF = 0x0040, FlagSF = 0x0080,
                         FlagTF = 0x0100, FlagIF = 0x0200, FlagDF = 0x0400, FlagOF = 0x0800;

        /// <summary>Return-address segment used as the "stop" sentinel when the CPU is entered via <see cref="CallFar"/>/<see cref="RunInterrupt"/>.</summary>
        public const int SentinelSegment = 0xFE00;

        // General registers (stored as 16-bit values)
        public int AX, BX, CX, DX, SI, DI, BP, SP, IP, CS, DS, ES, SS, Flags = 0x0202;

        /// <summary>Optional direct 1 MB RAM array for zero-delegate DGROUP (0x5000) and stack (0x8D00/0x8F00) reads/writes.</summary>
        public byte[] DirectRam;
        public Func<int, int, byte> Read8 = (s, o) => 0;
        public Action<int, int, byte> Write8 = (s, o, v) => { };
        /// <summary>Optional bulk reader (segment, offset, dest, len) used by REP MOVS for speed.</summary>
        public Action<int, int, byte[], int> ReadBlock;
        /// <summary>Optional bulk writer (segment, offset, data, len) used by REP MOVS/STOS for speed.</summary>
        public Action<int, int, byte[], int> WriteBlock;
        public Func<int, int> InPort = p => 0xFF;
        public Action<int, int> OutPort = (p, v) => { };
        /// <summary>Software INT n hook. Return true when the interrupt was serviced in "high level" (registers updated); false to vector through the IVT.</summary>
        public Func<X86Cpu, int, bool> SoftwareInterrupt = (c, n) => false;
        public Func<int, (int Segment, int Offset)> GetVector = n => (0, 0);

        public long InstructionsExecuted { get; private set; }
        public string LastError { get; private set; }
        public int MaxInstructions { get; set; } = 60_000_000;

        private int _segOverride = -1;
        private bool _rep, _repZ;

        // ---------------------------------------------------------------- helpers
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int P16(int v) => v & 0xFFFF;
        public int Reg16(int i) => i switch { 0 => AX, 1 => CX, 2 => DX, 3 => BX, 4 => SP, 5 => BP, 6 => SI, _ => DI };
        public void SetReg16(int i, int v)
        {
            v &= 0xFFFF;
            switch (i) { case 0: AX = v; break; case 1: CX = v; break; case 2: DX = v; break; case 3: BX = v; break; case 4: SP = v; break; case 5: BP = v; break; case 6: SI = v; break; default: DI = v; break; }
        }
        public int Reg8(int i) => i switch
        {
            0 => AX & 0xFF, 1 => CX & 0xFF, 2 => DX & 0xFF, 3 => BX & 0xFF,
            4 => (AX >> 8) & 0xFF, 5 => (CX >> 8) & 0xFF, 6 => (DX >> 8) & 0xFF, _ => (BX >> 8) & 0xFF
        };
        public void SetReg8(int i, int v)
        {
            v &= 0xFF;
            switch (i)
            {
                case 0: AX = (AX & 0xFF00) | v; break; case 1: CX = (CX & 0xFF00) | v; break;
                case 2: DX = (DX & 0xFF00) | v; break; case 3: BX = (BX & 0xFF00) | v; break;
                case 4: AX = (AX & 0x00FF) | (v << 8); break; case 5: CX = (CX & 0x00FF) | (v << 8); break;
                case 6: DX = (DX & 0x00FF) | (v << 8); break; default: BX = (BX & 0x00FF) | (v << 8); break;
            }
        }
        private int GetSeg(int i) => i switch { 0 => ES, 1 => CS, 2 => SS, _ => DS };
        private void SetSeg(int i, int v) { v &= 0xFFFF; switch (i) { case 0: ES = v; break; case 1: CS = v; break; case 2: SS = v; break; default: DS = v; break; } }

        private bool GetFlag(int f) => (Flags & f) != 0;
        private void SetFlag(int f, bool on) { if (on) Flags |= f; else Flags &= ~f; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Fetch8() { int v = Rd8(CS, IP); IP = P16(IP + 1); return v; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Fetch16() { int lo = Fetch8(); int hi = Fetch8(); return lo | (hi << 8); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Rd8(int seg, int off)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            var ram = DirectRam;
            if (ram != null && (s == 0x5000 || s == 0x8F00 || s == 0x8D00))
                return ram[(s << 4) + o];
            return Read8(s, o);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int Rd16(int seg, int off) => Rd8(seg, off) | (Rd8(seg, off + 1) << 8);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Wr8(int seg, int off, int v)
        {
            int s = seg & 0xFFFF;
            int o = off & 0xFFFF;
            var ram = DirectRam;
            if (ram != null && (s == 0x5000 || s == 0x8F00 || s == 0x8D00))
            {
                ram[(s << 4) + o] = (byte)v;
                return;
            }
            Write8(s, o, (byte)v);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Wr16(int seg, int off, int v) { Wr8(seg, off, v); Wr8(seg, off + 1, v >> 8); }

        public void Push(int v) { SP = P16(SP - 2); Wr16(SS, SP, v); }
        public int Pop() { int v = Rd16(SS, SP); SP = P16(SP + 2); return v; }

        // ---------------------------------------------------------------- ModRM
        private int _mod, _reg, _rm, _eaSeg, _eaOff;

        private void DecodeModRm()
        {
            int b = Fetch8();
            _mod = b >> 6; _reg = (b >> 3) & 7; _rm = b & 7;
            if (_mod == 3) return;
            int off; int defSeg = DS;
            switch (_rm)
            {
                case 0: off = BX + SI; break;
                case 1: off = BX + DI; break;
                case 2: off = BP + SI; defSeg = SS; break;
                case 3: off = BP + DI; defSeg = SS; break;
                case 4: off = SI; break;
                case 5: off = DI; break;
                case 6: off = BP; defSeg = SS; break;
                default: off = BX; break;
            }
            if (_mod == 0 && _rm == 6) { off = Fetch16(); defSeg = DS; }
            else if (_mod == 1) off += (sbyte)Fetch8();
            else if (_mod == 2) off += Fetch16();
            _eaOff = P16(off);
            _eaSeg = _segOverride >= 0 ? _segOverride : defSeg;
        }

        private int ReadRm(bool word)
        {
            if (_mod == 3) return word ? Reg16(_rm) : Reg8(_rm);
            return word ? Rd16(_eaSeg, _eaOff) : Rd8(_eaSeg, _eaOff);
        }
        private void WriteRm(bool word, int v)
        {
            if (_mod == 3) { if (word) SetReg16(_rm, v); else SetReg8(_rm, v); return; }
            if (word) Wr16(_eaSeg, _eaOff, v); else Wr8(_eaSeg, _eaOff, v);
        }
        private int ReadReg(bool word) => word ? Reg16(_reg) : Reg8(_reg);
        private void WriteReg(bool word, int v) { if (word) SetReg16(_reg, v); else SetReg8(_reg, v); }

        private static readonly bool[] ParityTable = BuildParityTable();
        private static bool[] BuildParityTable()
        {
            var t = new bool[256];
            for (int i = 0; i < 256; i++)
            {
                int v = i, bits = 0;
                while (v != 0) { bits += v & 1; v >>= 1; }
                t[i] = (bits & 1) == 0;
            }
            return t;
        }

        // ---------------------------------------------------------------- ALU
        private void SetSzp(int r, bool word)
        {
            int mask = word ? 0xFFFF : 0xFF;
            r &= mask;
            SetFlag(FlagZF, r == 0);
            SetFlag(FlagSF, (r & (word ? 0x8000 : 0x80)) != 0);
            SetFlag(FlagPF, ParityTable[r & 0xFF]);
        }

        private int Alu(int op, int a, int b, bool word)
        {
            int mask = word ? 0xFFFF : 0xFF; int sign = word ? 0x8000 : 0x80;
            a &= mask; b &= mask; int r;
            switch (op)
            {
                case 0: case 2: // ADD / ADC
                {
                    int c = (op == 2 && GetFlag(FlagCF)) ? 1 : 0;
                    int full = a + b + c; r = full & mask;
                    SetFlag(FlagCF, full > mask);
                    SetFlag(FlagAF, ((a ^ b ^ r) & 0x10) != 0);
                    SetFlag(FlagOF, ((a ^ r) & (b ^ r) & sign) != 0);
                    SetSzp(r, word); return r;
                }
                case 3: case 5: case 7: // SBB / SUB / CMP
                {
                    int c = (op == 3 && GetFlag(FlagCF)) ? 1 : 0;
                    int full = a - b - c; r = full & mask;
                    SetFlag(FlagCF, full < 0);
                    SetFlag(FlagAF, ((a ^ b ^ r) & 0x10) != 0);
                    SetFlag(FlagOF, ((a ^ b) & (a ^ r) & sign) != 0);
                    SetSzp(r, word); return op == 7 ? a : r;
                }
                case 1: r = a | b; break;
                case 4: r = a & b; break;
                default: r = a ^ b; break; // 6
            }
            SetFlag(FlagCF, false); SetFlag(FlagOF, false); SetFlag(FlagAF, false); SetSzp(r, word);
            return r;
        }

        private int IncDec(int v, bool inc, bool word)
        {
            bool cf = GetFlag(FlagCF);
            int r = Alu(inc ? 0 : 5, v, 1, word);
            SetFlag(FlagCF, cf);
            return r;
        }

        private int Shift(int op, int v, int count, bool word)
        {
            count &= 0x1F;
            if (count == 0) return v;
            int bits = word ? 16 : 8; int mask = word ? 0xFFFF : 0xFF; int sign = word ? 0x8000 : 0x80;
            v &= mask;
            for (int i = 0; i < count; i++)
            {
                int old = v;
                switch (op)
                {
                    case 0: v = ((v << 1) | (v >> (bits - 1))) & mask; SetFlag(FlagCF, (v & 1) != 0); SetFlag(FlagOF, ((v & sign) != 0) != GetFlag(FlagCF)); break; // ROL
                    case 1: v = ((v >> 1) | ((v & 1) << (bits - 1))) & mask; SetFlag(FlagCF, (v & sign) != 0); SetFlag(FlagOF, ((v ^ (v << 1)) & sign) != 0); break; // ROR
                    case 2: { int c = GetFlag(FlagCF) ? 1 : 0; SetFlag(FlagCF, (v & sign) != 0); v = ((v << 1) | c) & mask; SetFlag(FlagOF, ((v & sign) != 0) != GetFlag(FlagCF)); break; } // RCL
                    case 3: { int c = GetFlag(FlagCF) ? 1 : 0; SetFlag(FlagCF, (v & 1) != 0); v = ((v >> 1) | (c << (bits - 1))) & mask; SetFlag(FlagOF, ((v ^ (v << 1)) & sign) != 0); break; } // RCR
                    case 4: case 6: SetFlag(FlagCF, (v & sign) != 0); v = (v << 1) & mask; SetFlag(FlagOF, ((v & sign) != 0) != GetFlag(FlagCF)); SetSzp(v, word); break; // SHL
                    case 5: SetFlag(FlagCF, (v & 1) != 0); SetFlag(FlagOF, (old & sign) != 0); v >>= 1; SetSzp(v, word); break; // SHR
                    default: SetFlag(FlagCF, (v & 1) != 0); v = (v >> 1) | (v & sign); SetFlag(FlagOF, false); SetSzp(v, word); break; // SAR
                }
            }
            return v;
        }

        private bool Cond(int cc)
        {
            bool r = (cc >> 1) switch
            {
                0 => GetFlag(FlagOF),
                1 => GetFlag(FlagCF),
                2 => GetFlag(FlagZF),
                3 => GetFlag(FlagCF) || GetFlag(FlagZF),
                4 => GetFlag(FlagSF),
                5 => GetFlag(FlagPF),
                6 => GetFlag(FlagSF) != GetFlag(FlagOF),
                _ => GetFlag(FlagZF) || (GetFlag(FlagSF) != GetFlag(FlagOF))
            };
            return (cc & 1) != 0 ? !r : r;
        }

        /// <summary>Resets general registers and flags for clean reuse of a cached X86Cpu instance.</summary>
        public void ResetState()
        {
            AX = BX = CX = DX = SI = DI = BP = SP = IP = CS = DS = ES = SS = 0;
            Flags = 0x0202;
            _segOverride = -1;
            _rep = false;
            _repZ = false;
            LastError = null;
        }

        // ---------------------------------------------------------------- control transfer entry points
        /// <summary>Calls <c>seg:off</c> as a far routine on the given stack with the supplied (left-to-right) word arguments pushed QuickBASIC-style, and runs until it returns.</summary>
        public bool CallFar(int seg, int off, int stackSeg, int stackTop, int[] pushedWords) =>
            CallFar(seg, off, stackSeg, stackTop, pushedWords, pushedWords?.Length ?? 0);

        /// <summary>Zero-allocation CallFar overload taking an explicit argument count from a reusable buffer.</summary>
        public bool CallFar(int seg, int off, int stackSeg, int stackTop, int[] pushedWords, int pushedCount)
        {
            SS = stackSeg & 0xFFFF; SP = stackTop & 0xFFFF;
            for (int i = 0; i < pushedCount; i++) Push(pushedWords[i]);
            Push(SentinelSegment); Push(0); // far return address: CS pushed first, IP last (RETF pops IP then CS)
            CS = seg & 0xFFFF; IP = off & 0xFFFF;
            return RunUntilSentinel();
        }

        /// <summary>Vectors into a real in-memory interrupt service routine (IRET to sentinel ends the run).</summary>
        public bool RunInterrupt(int seg, int off, int stackSeg, int stackTop)
        {
            SS = stackSeg & 0xFFFF; SP = stackTop & 0xFFFF;
            Push(Flags); Push(SentinelSegment); Push(0);
            SetFlag(FlagIF, false); SetFlag(FlagTF, false);
            CS = seg & 0xFFFF; IP = off & 0xFFFF;
            return RunUntilSentinel();
        }

        private bool RunUntilSentinel()
        {
            LastError = null; long start = InstructionsExecuted;
            while (CS != SentinelSegment)
            {
                if (InstructionsExecuted - start > MaxInstructions) { LastError = "x86 instruction budget exceeded (possible infinite loop)."; return false; }
                if (!Step()) return false;
            }
            return true;
        }

        private void DoInterrupt(int n)
        {
            if (SoftwareInterrupt(this, n)) return;
            var (vs, vo) = GetVector(n);
            Push(Flags); Push(CS); Push(IP);
            SetFlag(FlagIF, false); SetFlag(FlagTF, false);
            CS = vs; IP = vo;
        }

        // ---------------------------------------------------------------- the interpreter
        private bool Step()
        {
            _segOverride = -1; _rep = false;
            int startIp = IP;
            int op;
            while (true)
            {
                op = Fetch8();
                switch (op)
                {
                    case 0x26: _segOverride = ES; continue;
                    case 0x2E: _segOverride = CS; continue;
                    case 0x36: _segOverride = SS; continue;
                    case 0x3E: _segOverride = DS; continue;
                    case 0xF2: _rep = true; _repZ = false; continue;
                    case 0xF3: _rep = true; _repZ = true; continue;
                    case 0xF0: continue; // LOCK
                }
                break;
            }
            InstructionsExecuted++;

            // ALU group 00-3F
            if (op < 0x40 && (op & 7) < 6)
            {
                int aop = op >> 3; int kind = op & 7; bool word = (kind & 1) != 0;
                if (kind < 4)
                {
                    DecodeModRm();
                    int a, b;
                    if ((kind & 2) == 0) { a = ReadRm(word); b = ReadReg(word); int r = Alu(aop, a, b, word); if (aop != 7) WriteRm(word, r); }
                    else { a = ReadReg(word); b = ReadRm(word); int r = Alu(aop, a, b, word); if (aop != 7) WriteReg(word, r); }
                }
                else
                {
                    int imm = word ? Fetch16() : Fetch8();
                    int a = word ? AX : AX & 0xFF; int r = Alu(aop, a, imm, word);
                    if (aop != 7) { if (word) AX = r; else SetReg8(0, r); }
                }
                return true;
            }

            switch (op)
            {
                case 0x06: Push(ES); return true;
                case 0x07: ES = Pop(); return true;
                case 0x0E: Push(CS); return true;
                case 0x16: Push(SS); return true;
                case 0x17: SS = Pop(); return true;
                case 0x1E: Push(DS); return true;
                case 0x1F: DS = Pop(); return true;
                case 0x27: case 0x2F: case 0x37: case 0x3F: // DAA/DAS/AAA/AAS (rare) - approximate
                {
                    int al = AX & 0xFF;
                    if (op == 0x27 || op == 0x2F)
                    {
                        bool oldCf = GetFlag(FlagCF);
                        if ((al & 0xF) > 9 || GetFlag(FlagAF)) { al += op == 0x27 ? 6 : -6; SetFlag(FlagAF, true); }
                        if ((AX & 0xFF) > 0x99 || oldCf) { al += op == 0x27 ? 0x60 : -0x60; SetFlag(FlagCF, true); }
                        SetReg8(0, al); SetSzp(al, false);
                    }
                    else
                    {
                        if ((al & 0xF) > 9 || GetFlag(FlagAF)) { AX = P16(AX + (op == 0x37 ? 0x106 : -0x106)); SetFlag(FlagAF, true); SetFlag(FlagCF, true); }
                        else { SetFlag(FlagAF, false); SetFlag(FlagCF, false); }
                        SetReg8(0, AX & 0x0F);
                    }
                    return true;
                }
                case 0x60: { int sp = SP; Push(AX); Push(CX); Push(DX); Push(BX); Push(sp); Push(BP); Push(SI); Push(DI); return true; }
                case 0x61: { DI = Pop(); SI = Pop(); BP = Pop(); Pop(); BX = Pop(); DX = Pop(); CX = Pop(); AX = Pop(); return true; }
                case 0x68: Push(Fetch16()); return true;
                case 0x6A: Push((sbyte)Fetch8() & 0xFFFF); return true;
                case 0x69: case 0x6B:
                {
                    DecodeModRm(); int a = (short)ReadRm(true); int imm = op == 0x69 ? (short)Fetch16() : (sbyte)Fetch8();
                    int full = a * imm; WriteReg(true, full); bool ovf = full != (short)full; SetFlag(FlagCF, ovf); SetFlag(FlagOF, ovf); return true;
                }
            }

            if (op >= 0x40 && op <= 0x47) { SetReg16(op & 7, IncDec(Reg16(op & 7), true, true)); return true; }
            if (op >= 0x48 && op <= 0x4F) { SetReg16(op & 7, IncDec(Reg16(op & 7), false, true)); return true; }
            if (op >= 0x50 && op <= 0x57) { Push(Reg16(op & 7)); return true; }
            if (op >= 0x58 && op <= 0x5F) { int v = Pop(); SetReg16(op & 7, v); return true; }
            if (op >= 0x70 && op <= 0x7F) { int d = (sbyte)Fetch8(); if (Cond(op & 0xF)) IP = P16(IP + d); return true; }

            switch (op)
            {
                case 0x80: case 0x81: case 0x82: case 0x83:
                {
                    bool word = (op & 1) != 0; DecodeModRm();
                    int a = ReadRm(word); int imm;
                    if (op == 0x81) imm = Fetch16(); else if (op == 0x83) imm = (sbyte)Fetch8() & 0xFFFF; else imm = Fetch8();
                    int r = Alu(_reg, a, imm, word); if (_reg != 7) WriteRm(word, r); return true;
                }
                case 0x84: case 0x85: { bool w = (op & 1) != 0; DecodeModRm(); Alu(4, ReadRm(w), ReadReg(w), w); return true; }
                case 0x86: case 0x87: { bool w = (op & 1) != 0; DecodeModRm(); int a = ReadRm(w), b = ReadReg(w); WriteRm(w, b); WriteReg(w, a); return true; }
                case 0x88: case 0x89: { bool w = (op & 1) != 0; DecodeModRm(); WriteRm(w, ReadReg(w)); return true; }
                case 0x8A: case 0x8B: { bool w = (op & 1) != 0; DecodeModRm(); WriteReg(w, ReadRm(w)); return true; }
                case 0x8C: DecodeModRm(); WriteRm(true, GetSeg(_reg & 3)); return true;
                case 0x8D: DecodeModRm(); SetReg16(_reg, _eaOff); return true;
                case 0x8E: DecodeModRm(); SetSeg(_reg & 3, ReadRm(true)); return true;
                case 0x8F: DecodeModRm(); { int v = Pop(); WriteRm(true, v); } return true;
                case 0x90: return true;
                case 0x91: case 0x92: case 0x93: case 0x94: case 0x95: case 0x96: case 0x97:
                { int r = op & 7; int t = AX; AX = Reg16(r); SetReg16(r, t); return true; }
                case 0x98: AX = (sbyte)(AX & 0xFF) & 0xFFFF; return true;
                case 0x99: DX = (AX & 0x8000) != 0 ? 0xFFFF : 0; return true;
                case 0x9A: { int o = Fetch16(); int s = Fetch16(); Push(CS); Push(IP); CS = s; IP = o; return true; }
                case 0x9B: return true;
                case 0x9C: Push(Flags); return true;
                case 0x9D: Flags = (Pop() & 0x0FD5) | 0x0002; return true;
                case 0x9E: Flags = (Flags & 0xFF00) | ((AX >> 8) & 0xD5) | 0x02; return true;
                case 0x9F: AX = (AX & 0x00FF) | ((Flags & 0xFF) << 8); return true;
                case 0xA0: { int o = Fetch16(); SetReg8(0, Rd8(_segOverride >= 0 ? _segOverride : DS, o)); return true; }
                case 0xA1: { int o = Fetch16(); AX = Rd16(_segOverride >= 0 ? _segOverride : DS, o); return true; }
                case 0xA2: { int o = Fetch16(); Wr8(_segOverride >= 0 ? _segOverride : DS, o, AX); return true; }
                case 0xA3: { int o = Fetch16(); Wr16(_segOverride >= 0 ? _segOverride : DS, o, AX); return true; }
                case 0xA4: case 0xA5: case 0xA6: case 0xA7: case 0xAA: case 0xAB: case 0xAC: case 0xAD: case 0xAE: case 0xAF:
                    StringOp(op); return true;
                case 0xA8: { int imm = Fetch8(); Alu(4, AX & 0xFF, imm, false); return true; }
                case 0xA9: { int imm = Fetch16(); Alu(4, AX, imm, true); return true; }
                case 0xC0: case 0xC1: case 0xD0: case 0xD1: case 0xD2: case 0xD3:
                {
                    bool w = (op & 1) != 0; DecodeModRm(); int v = ReadRm(w); int cnt;
                    if (op == 0xC0 || op == 0xC1) cnt = Fetch8(); else if (op == 0xD0 || op == 0xD1) cnt = 1; else cnt = CX & 0xFF;
                    WriteRm(w, Shift(_reg, v, cnt, w)); return true;
                }
                case 0xC2: { int n = Fetch16(); IP = Pop(); SP = P16(SP + n); return true; }
                case 0xC3: IP = Pop(); return true;
                case 0xC4: case 0xC5: { DecodeModRm(); int o = Rd16(_eaSeg, _eaOff); int s = Rd16(_eaSeg, _eaOff + 2); SetReg16(_reg, o); if (op == 0xC4) ES = s; else DS = s; return true; }
                case 0xC6: case 0xC7: { bool w = (op & 1) != 0; DecodeModRm(); int imm = w ? Fetch16() : Fetch8(); WriteRm(w, imm); return true; }
                case 0xCA: { int n = Fetch16(); IP = Pop(); CS = Pop(); SP = P16(SP + n); return true; }
                case 0xCB: IP = Pop(); CS = Pop(); return true;
                case 0xCC: DoInterrupt(3); return true;
                case 0xCD: DoInterrupt(Fetch8()); return true;
                case 0xCF: IP = Pop(); CS = Pop(); Flags = (Pop() & 0x0FD5) | 0x0002; return true;
                case 0xD4: { int b = Fetch8(); int al = AX & 0xFF; AX = ((al / b) << 8) | (al % b); SetSzp(AX & 0xFF, false); return true; }
                case 0xD5: { int b = Fetch8(); int al = ((AX >> 8) * b + (AX & 0xFF)) & 0xFF; AX = al; SetSzp(al, false); return true; }
                case 0xD7: SetReg8(0, Rd8(_segOverride >= 0 ? _segOverride : DS, BX + (AX & 0xFF))); return true;
                case 0xD8: case 0xD9: case 0xDA: case 0xDB: case 0xDC: case 0xDD: case 0xDE: case 0xDF: DecodeModRm(); return true; // FPU: ignored
                case 0xE0: case 0xE1: case 0xE2:
                {
                    int d = (sbyte)Fetch8(); CX = P16(CX - 1); bool take = CX != 0;
                    if (op == 0xE0) take &= !GetFlag(FlagZF); else if (op == 0xE1) take &= GetFlag(FlagZF);
                    if (take) IP = P16(IP + d); return true;
                }
                case 0xE3: { int d = (sbyte)Fetch8(); if (CX == 0) IP = P16(IP + d); return true; }
                case 0xE4: { int p = Fetch8(); SetReg8(0, InPort(p)); return true; }
                case 0xE5: { int p = Fetch8(); int lo = InPort(p), hi = InPort(p + 1); AX = (lo & 0xFF) | ((hi & 0xFF) << 8); return true; }
                case 0xE6: { int p = Fetch8(); OutPort(p, AX & 0xFF); return true; }
                case 0xE7: { int p = Fetch8(); OutPort(p, AX & 0xFF); OutPort(p + 1, (AX >> 8) & 0xFF); return true; }
                case 0xE8: { int d = Fetch16(); Push(IP); IP = P16(IP + d); return true; }
                case 0xE9: { int d = Fetch16(); IP = P16(IP + d); return true; }
                case 0xEA: { int o = Fetch16(); int s = Fetch16(); CS = s; IP = o; return true; }
                case 0xEB: { int d = (sbyte)Fetch8(); IP = P16(IP + d); return true; }
                case 0xEC: SetReg8(0, InPort(DX)); return true;
                case 0xED: { int lo = InPort(DX), hi = InPort(DX + 1); AX = (lo & 0xFF) | ((hi & 0xFF) << 8); return true; }
                case 0xEE: OutPort(DX, AX & 0xFF); return true;
                case 0xEF: OutPort(DX, AX & 0xFF); OutPort(DX + 1, (AX >> 8) & 0xFF); return true;
                case 0xF4: LastError = "HLT executed."; return false;
                case 0xF5: SetFlag(FlagCF, !GetFlag(FlagCF)); return true;
                case 0xF6: case 0xF7: return GroupF6F7((op & 1) != 0);
                case 0xF8: SetFlag(FlagCF, false); return true;
                case 0xF9: SetFlag(FlagCF, true); return true;
                case 0xFA: SetFlag(FlagIF, false); return true;
                case 0xFB: SetFlag(FlagIF, true); return true;
                case 0xFC: SetFlag(FlagDF, false); return true;
                case 0xFD: SetFlag(FlagDF, true); return true;
                case 0xFE: { DecodeModRm(); int v = ReadRm(false); WriteRm(false, IncDec(v, _reg == 0, false)); return true; }
                case 0xFF: return GroupFF();
            }

            if (op >= 0xB0 && op <= 0xB7) { SetReg8(op & 7, Fetch8()); return true; }
            if (op >= 0xB8 && op <= 0xBF) { SetReg16(op & 7, Fetch16()); return true; }

            LastError = $"Unsupported x86 opcode 0x{op:X2} at {CS:X4}:{startIp:X4}.";
            return false;
        }

        private bool GroupF6F7(bool w)
        {
            DecodeModRm(); int v = ReadRm(w);
            switch (_reg)
            {
                case 0: case 1: { int imm = w ? Fetch16() : Fetch8(); Alu(4, v, imm, w); return true; }
                case 2: WriteRm(w, ~v); return true;
                case 3: { int r = Alu(5, 0, v, w); WriteRm(w, r); SetFlag(FlagCF, (v & (w ? 0xFFFF : 0xFF)) != 0); return true; }
                case 4: // MUL
                    if (w) { long r = (long)AX * (v & 0xFFFF); AX = (int)(r & 0xFFFF); DX = (int)((r >> 16) & 0xFFFF); bool hi = DX != 0; SetFlag(FlagCF, hi); SetFlag(FlagOF, hi); }
                    else { int r = (AX & 0xFF) * (v & 0xFF); AX = r & 0xFFFF; bool hi = (r >> 8) != 0; SetFlag(FlagCF, hi); SetFlag(FlagOF, hi); }
                    return true;
                case 5: // IMUL
                    if (w) { long r = (long)(short)AX * (short)v; AX = (int)(r & 0xFFFF); DX = (int)((r >> 16) & 0xFFFF); bool ov = r != (short)r; SetFlag(FlagCF, ov); SetFlag(FlagOF, ov); }
                    else { int r = (sbyte)(AX & 0xFF) * (sbyte)v; AX = r & 0xFFFF; bool ov = r != (sbyte)r; SetFlag(FlagCF, ov); SetFlag(FlagOF, ov); }
                    return true;
                case 6: // DIV
                    if (w) { long n = ((long)DX << 16) | (uint)AX; int d = v & 0xFFFF; if (d == 0 || n / d > 0xFFFF) { DoInterrupt(0); return true; } AX = (int)(n / d); DX = (int)(n % d); }
                    else { int n = AX; int d = v & 0xFF; if (d == 0 || n / d > 0xFF) { DoInterrupt(0); return true; } AX = ((n % d) << 8) | (n / d); }
                    return true;
                default: // IDIV
                    if (w) { long n = ((long)(short)DX << 16) | (uint)(ushort)AX; int d = (short)v; if (d == 0 || n / d > 32767 || n / d < -32768) { DoInterrupt(0); return true; } AX = (int)(n / d) & 0xFFFF; DX = (int)(n % d) & 0xFFFF; }
                    else { int n = (short)AX; int d = (sbyte)v; if (d == 0 || n / d > 127 || n / d < -128) { DoInterrupt(0); return true; } AX = (((n % d) & 0xFF) << 8) | ((n / d) & 0xFF); }
                    return true;
            }
        }

        private bool GroupFF()
        {
            DecodeModRm();
            switch (_reg)
            {
                case 0: case 1: { int v = ReadRm(true); WriteRm(true, IncDec(v, _reg == 0, true)); return true; }
                case 2: { int t = ReadRm(true); Push(IP); IP = t; return true; }
                case 3: { int o = Rd16(_eaSeg, _eaOff), s = Rd16(_eaSeg, _eaOff + 2); Push(CS); Push(IP); CS = s; IP = o; return true; }
                case 4: IP = ReadRm(true); return true;
                case 5: { int o = Rd16(_eaSeg, _eaOff), s = Rd16(_eaSeg, _eaOff + 2); CS = s; IP = o; return true; }
                case 6: { int v = ReadRm(true); Push(v); return true; }
            }
            LastError = "Unsupported FF /" + _reg; return false;
        }

        private void StringOp(int op)
        {
            bool word = (op & 1) != 0; int step = (word ? 2 : 1) * (GetFlag(FlagDF) ? -1 : 1);
            int srcSeg = _segOverride >= 0 ? _segOverride : DS;
            bool isCmp = op == 0xA6 || op == 0xA7 || op == 0xAE || op == 0xAF;

            // Fast path: forward REP MOVS / STOS
            if (_rep && !GetFlag(FlagDF) && CX > 1 && WriteBlock != null && (op == 0xA4 || op == 0xA5 || op == 0xAA || op == 0xAB))
            {
                int count = CX; int bytes = count * (word ? 2 : 1);
                if (DI + bytes <= 0x10000 && (op >= 0xAA || SI + bytes <= 0x10000))
                {
                    byte[] buf = new byte[bytes];
                    if (op == 0xA4 || op == 0xA5)
                    {
                        if (ReadBlock != null) ReadBlock(srcSeg, SI, buf, bytes);
                        else { for (int i = 0; i < bytes; i++) buf[i] = (byte)Rd8(srcSeg, SI + i); }
                        SI = P16(SI + bytes);
                    }
                    else
                    {
                        for (int i = 0; i < bytes; i++) buf[i] = (byte)(word ? ((i & 1) == 0 ? AX & 0xFF : (AX >> 8) & 0xFF) : AX & 0xFF);
                    }
                    WriteBlock(ES, DI, buf, bytes); DI = P16(DI + bytes); CX = 0; InstructionsExecuted += count; return;
                }
            }

            do
            {
                if (_rep && CX == 0) break;
                switch (op)
                {
                    case 0xA4: Wr8(ES, DI, Rd8(srcSeg, SI)); SI = P16(SI + step); DI = P16(DI + step); break;
                    case 0xA5: Wr16(ES, DI, Rd16(srcSeg, SI)); SI = P16(SI + step); DI = P16(DI + step); break;
                    case 0xA6: Alu(7, Rd8(srcSeg, SI), Rd8(ES, DI), false); SI = P16(SI + step); DI = P16(DI + step); break;
                    case 0xA7: Alu(7, Rd16(srcSeg, SI), Rd16(ES, DI), true); SI = P16(SI + step); DI = P16(DI + step); break;
                    case 0xAA: Wr8(ES, DI, AX); DI = P16(DI + step); break;
                    case 0xAB: Wr16(ES, DI, AX); DI = P16(DI + step); break;
                    case 0xAC: SetReg8(0, Rd8(srcSeg, SI)); SI = P16(SI + step); break;
                    case 0xAD: AX = Rd16(srcSeg, SI); SI = P16(SI + step); break;
                    case 0xAE: Alu(7, AX & 0xFF, Rd8(ES, DI), false); DI = P16(DI + step); break;
                    default: Alu(7, AX, Rd16(ES, DI), true); DI = P16(DI + step); break;
                }
                if (!_rep) break;
                CX = P16(CX - 1);
                InstructionsExecuted++;
                if (isCmp && GetFlag(FlagZF) != _repZ) break;
            } while (CX != 0);
        }
    }
}
