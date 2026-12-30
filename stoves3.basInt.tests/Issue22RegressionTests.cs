using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    /// <summary>
    /// Regression and correctness tests for Issue #22 performance optimizations:
    /// flat 1 MB RAM + EMS page buffer cache, X86Cpu DirectRam + CallFar,
    /// flat 1D/2D array backing, trampolined loops, ExecutionFrame pooling,
    /// tight numeric DO counter loop fast path, and DGROUP string cache invalidation.
    /// </summary>
    public class Issue22RegressionTests
    {
        [Fact]
        public void PcMemoryMap_And_VirtualEms_FlatBacking_ReadWriteUnmapDeallocate()
        {
            var mem = new PcMemoryMap();
            byte[] block = { 0x11, 0x22, 0x33, 0x44, 0x55 };
            mem.WriteRamBlock(0x5000, 0x2000, block, block.Length);

            for (int i = 0; i < block.Length; i++)
            {
                Assert.Equal(block[i], mem.ReadRamByteDirect(0x52000 + i));
                Assert.Equal(block[i], mem.ReadByte(0x5000, 0x2000 + i, host: null));
            }

            // EMS allocate (AH=43h), map (AH=44h), write/read via cached page buffer, unmap, deallocate (AH=45h)
            int ax = 0x4300, bx = 2, dx = 0;
            mem.Ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);
            int handle = dx;

            ax = 0x4400; // physical page 0
            bx = 0;      // logical page 0
            dx = handle;
            mem.Ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);

            mem.Ems.Write(0xD0000 + 123, 0xAB);
            Assert.Equal(0xAB, mem.Ems.Read(0xD0000 + 123));

            // Unmap physical page 0 (BX = 0xFFFF) -> reads must return 0
            ax = 0x4400;
            bx = 0xFFFF;
            dx = handle;
            mem.Ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, mem.Ems.Read(0xD0000 + 123));

            // Re-map logical page 0 -> data preserved
            ax = 0x4400;
            bx = 0;
            dx = handle;
            mem.Ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0xAB, mem.Ems.Read(0xD0000 + 123));

            // Deallocate handle -> cached mapping cleared, reads return 0
            ax = 0x4500;
            bx = 0;
            dx = handle;
            mem.Ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, mem.Ems.Read(0xD0000 + 123));
        }

        [Fact]
        public async Task TrampolinedLoops_NestedForWhileDoSelectCase_ExitAndSiblingGotoAndOnError()
        {
            const string bas = @"
DIM total AS LONG
total = 0
FOR i = 1 TO 10
    IF i = 6 THEN EXIT FOR
    total = total + i
NEXT i

w = 0
WHILE w < 5
    w = w + 1
WEND

d = 0
DO
    d = d + 1
    IF d = 4 THEN EXIT DO
LOOP WHILE d < 100

selHit = 0
x = 1
SELECT CASE x
    CASE 1
        selHit = 10
        GOTO SiblingTarget
    CASE 2
SiblingTarget:
        selHit = selHit + 5
END SELECT

ON ERROR GOTO ErrHandler
errCaught = 0
FOR k = 1 TO 3
    IF k = 2 THEN OPEN ""NONEXISTENT_ISSUE22_FILE.TMP"" FOR INPUT AS #1
NEXT k
ON ERROR GOTO 0
PRINT total; w; d; selHit; errCaught
END

ErrHandler:
errCaught = ERR
RESUME NEXT
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("LOOPTEST.BAS", bas, mountToDrive: false);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await session.Interpreter.RunAsync(cts.Token);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            // total=1+2+3+4+5=15, w=5, d=4, selHit=15, errCaught=53
            Assert.Contains("15", text);
            Assert.Contains("53", text);
            var tel = session.GetTelemetry();
            Assert.Equal("15", tel.Variables.First(v => v.Name == "TOTAL").ValueDisplay);
            Assert.Equal("5", tel.Variables.First(v => v.Name == "W").ValueDisplay);
            Assert.Equal("4", tel.Variables.First(v => v.Name == "D").ValueDisplay);
            Assert.Equal("15", tel.Variables.First(v => v.Name == "SELHIT").ValueDisplay);
            Assert.Equal("53", tel.Variables.First(v => v.Name == "ERRCAUGHT").ValueDisplay);
        }

        [Fact]
        public async Task TightNumericDoLoop_TurboFastPath_ExactFinalValueAndHighThroughput()
        {
            const string bas = @"
TYPE GameCfg
    delay AS LONG
END TYPE
DIM SHARED Game AS GameCfg
Game.delay = 250000
delay& = 0
DO
    delay& = delay& + 1
LOOP WHILE delay& < Game.delay

down& = 5000
DO
    down& = down& - 2
LOOP UNTIL down& <= 100
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.Config.AuthenticSleepTiming = false;
            session.LoadProgram("TIGHTDO.BAS", bas, mountToDrive: false);

            var sw = Stopwatch.StartNew();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await session.Interpreter.RunAsync(cts.Token);
            sw.Stop();

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            var tel = session.GetTelemetry();
            Assert.Equal("250000", tel.Variables.First(v => v.Name == "DELAY&").ValueDisplay);
            Assert.Equal("100", tel.Variables.First(v => v.Name == "DOWN&").ValueDisplay);
            Assert.True(tel.InstructionsExecuted >= 252_000, $"Expected exact instruction accounting >= 252,000, got {tel.InstructionsExecuted}");
            Assert.True(sw.ElapsedMilliseconds < 1500, $"Expected tight DO loop to finish quickly in Turbo mode, took {sw.ElapsedMilliseconds}ms");
        }

        [Fact]
        public async Task Flat1D2DArrays_EraseRedim_And_PooledFrameByRefRecursion()
        {
            const string bas = @"
DECLARE SUB Accum (n%, total&)
DIM grid(1 TO 4, 1 TO 4) AS INTEGER
FOR r = 1 TO 4
    FOR c = 1 TO 4
        grid(r, c) = r * 10 + c
    NEXT c
NEXT r
sum2d = grid(1, 1) + grid(2, 3) + grid(4, 4)

ERASE grid
afterErase = grid(4, 4)

DIM v(0 TO 5) AS INTEGER
v(3) = 77
REDIM v(0 TO 10) AS INTEGER
afterRedim = v(3)
v(9) = 99
val9 = v(9)

res& = 0
Accum 6, res&
END

SUB Accum (n%, total&)
    IF n% <= 0 THEN EXIT SUB
    total& = total& + n%
    nextN% = n% - 1
    Accum nextN%, total&
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("ARRPOOL.BAS", bas, mountToDrive: false);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await session.Interpreter.RunAsync(cts.Token);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            var tel = session.GetTelemetry();
            // 11 + 23 + 44 = 78
            Assert.Equal("78", tel.Variables.First(v => v.Name == "SUM2D").ValueDisplay);
            Assert.Equal("0", tel.Variables.First(v => v.Name == "AFTERERASE").ValueDisplay);
            Assert.Equal("0", tel.Variables.First(v => v.Name == "AFTERREDIM").ValueDisplay);
            Assert.Equal("99", tel.Variables.First(v => v.Name == "VAL9").ValueDisplay);
            // 6+5+4+3+2+1 = 21
            Assert.Equal("21", tel.Variables.First(v => v.Name == "RES&").ValueDisplay);
        }

        [Fact]
        public async Task ScalarDgroupCache_And_DirectRamX86CallAbsolute_StayCoherentOnMutation()
        {
            const string bas = @"
s$ = ""ABCD""
DEF SEG = VARSEG(s$)
b1 = PEEK(VARPTR(s$) + 1)
s$ = ""WXYZ""
b2 = PEEK(VARPTR(s$) + 1)

' Poke directly into DGROUP at captured address p, verify PEEK(p+1) sees 65,
' then verify next VARPTR(s$) refreshes DGROUP from s$ after POKE invalidation
p = VARPTR(s$)
POKE p + 1, 65
b3 = PEEK(p + 1)
b4 = PEEK(VARPTR(s$) + 1)
DEF SEG

' Simple x86 CALL ABSOLUTE via reused X86Cpu + DirectRam: MOV AX, [BP+6]; ADD AX, 10; MOV BX, [BP+8]; MOV [BX], AX; RETF 4
' Stack frame after PUSH BP; MOV BP, SP: [BP+6]=last arg (outRef), [BP+8]=first arg (BYVAL inVal)
' Wait: QB pushes left-to-right, so arg0 (BYVAL 32) is at [BP+8], arg1 (outRef) is at [BP+6]
DIM asm$(1)
asm$(0) = CHR$(&H55) + CHR$(&H89) + CHR$(&HE5) + CHR$(&H8B) + CHR$(&H46) + CHR$(&H08) + CHR$(&H05) + CHR$(&H0A) + CHR$(&H00) + CHR$(&H8B) + CHR$(&H5E) + CHR$(&H06) + CHR$(&H89) + CHR$(&H07) + CHR$(&H5D) + CHR$(&HCA) + CHR$(&H04) + CHR$(&H00)
outVal% = 0
DEF SEG = VARSEG(asm$(0))
CALL ABSOLUTE(BYVAL 32, outVal%, SADD(asm$(0)))
CALL ABSOLUTE(BYVAL 50, outVal%, SADD(asm$(0)))
DEF SEG
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("DGROUP22.BAS", bas, mountToDrive: false);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await session.Interpreter.RunAsync(cts.Token);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            var tel = session.GetTelemetry();
            Assert.Equal("66", tel.Variables.First(v => v.Name == "B1").ValueDisplay); // 'B'
            Assert.Equal("88", tel.Variables.First(v => v.Name == "B2").ValueDisplay); // 'X'
            Assert.Equal("65", tel.Variables.First(v => v.Name == "B3").ValueDisplay); // poked 'A'
            Assert.Equal("88", tel.Variables.First(v => v.Name == "B4").ValueDisplay); // refreshed 'X' after DGROUP POKE invalidation
            Assert.Equal("60", tel.Variables.First(v => v.Name == "OUTVAL%").ValueDisplay); // 50 + 10 = 60
        }
    }
}
