using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issues10To12RegressionTests
    {
        [Fact]
        public async Task Issue12_DataWithKeywords_ParsesAndReadsAllItemsWithoutGosubError()
        {
            const string source = @"
CONST KeyWordCount = 9
DIM SHARED KeyWordTable$(KeyWordCount)

KeyData:
   DATA THEN, ELSE, GOSUB, GOTO, RESUME, RETURN, RESTORE, RUN, ERL, """"

RESTORE KeyData
FOR i = 0 TO KeyWordCount
   READ KeyWordTable$(i)
NEXT i
PRINT ""OK:"" + STR$(KeyWordCount)
END
";
            var program = QBasicParser.Parse(source, "REMLINE_DATA.BAS");
            Assert.Equal(10, program.DataItems.Count);
            Assert.Equal(
                new[] { "THEN", "ELSE", "GOSUB", "GOTO", "RESUME", "RETURN", "RESTORE", "RUN", "ERL", "" },
                program.DataItems.Select(x => x?.ToString() ?? "").ToArray());

            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("REMLINE_DATA.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Contains("OK: 9", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task Issue11_DataWithTrailingAndEmptyCommas_ReadsAllElevenSortDemoItems()
        {
            const string source = @"
DEFINT A-Z
CONST NUMOPTIONS = 11
DIM SHARED OptionTitle(1 TO NUMOPTIONS) AS STRING * 12

  DATA Insertion, Bubble, Heap, Exchange, Shell, Quick,
  DATA Toggle Sound, , <   (Slower), >   (Faster)

FOR I = 1 TO NUMOPTIONS
   READ OptionTitle(I)
NEXT I
PRINT ""COUNT="" + LTRIM$(STR$(NUMOPTIONS))
END
";
            var program = QBasicParser.Parse(source, "SORTDEMO_DATA.BAS");
            Assert.Equal(11, program.DataItems.Count);
            Assert.Equal("Insertion", program.DataItems[0]);
            Assert.Equal("Quick", program.DataItems[5]);
            Assert.Equal("", program.DataItems[6]);
            Assert.Equal("Toggle Sound", program.DataItems[7]);
            Assert.Equal("", program.DataItems[8]);

            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("SORTDEMO_DATA.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Contains("COUNT=11", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public void Issue10_PMapAndWindowAwarePoint_RoundTripCorrectly()
        {
            using var session = new WebQBasicSession(new ExportArchiveStore());
            var screen = session.Screen;
            screen.SetScreenMode(12, forceReset: true);
            screen.SetLogicalWindow(-4, -4, 4, 4, screenCoords: false);

            // Center (0, 0) in logical coords maps to center pixel of 640x480 (0..639, 0..479).
            double px = screen.PMap(0, 0);
            double py = screen.PMap(0, 1);
            Assert.InRange(px, 319.0, 320.0);
            Assert.InRange(py, 239.0, 240.0);

            // Inverse round-trip via PMAP(p, 2/3)
            Assert.InRange(screen.PMap(px, 2), -0.01, 0.01);
            Assert.InRange(screen.PMap(py, 3), -0.01, 0.01);

            // Draw pixel at logical (1, 1) with color 15 and read it back via WINDOW-aware POINT(x, y).
            var (dx, dy) = screen.MapLogicalPoint(1, 1);
            screen.DrawPset(dx, dy, 15);
            screen.SetLastLogicalPoint(1, 1);

            var lib = new QBasicLibrary();
            var color = lib.InvokeFunction("POINT", new[] { QBasicValue.FromNumber(1), QBasicValue.FromNumber(1) }, session, null);
            Assert.Equal(15, color.AsInt());

            var lx = lib.InvokeFunction("POINT", new[] { QBasicValue.FromInt(2) }, session, null);
            var ly = lib.InvokeFunction("POINT", new[] { QBasicValue.FromInt(3) }, session, null);
            Assert.InRange(lx.AsDouble(), 0.99, 1.01);
            Assert.InRange(ly.AsDouble(), 0.99, 1.01);

            var pmapBack = lib.InvokeFunction("PMAP", new[] { QBasicValue.FromNumber(py), QBasicValue.FromInt(3) }, session, null);
            Assert.InRange(pmapBack.AsDouble(), -0.01, 0.01);
        }

        [Fact]
        public void Issue10_BorderedPaint_ClearsInteriorEvenWhenSeedAlreadyMatchesFillColor()
        {
            var screen = new VirtualScreenBuffer();
            screen.SetScreenMode(12, forceReset: true);

            // Draw a closed white (15) box with an underlying color (5) inside it.
            screen.DrawLine(100, 100, 140, 140, 5, isBox: true, filled: true);
            screen.DrawLine(100, 100, 140, 140, 15, isBox: true, filled: false);

            // PRESET center to 0, then PAINT center with 0 bounded by 15 (same pattern as TORUS.BAS TileDraw).
            screen.DrawPset(120, 120, 0);
            screen.DrawPaint(120, 120, 0, 15);

            Assert.Equal(0, screen.GetPixelColor(105, 105));
            Assert.Equal(0, screen.GetPixelColor(135, 135));
            Assert.Equal(15, screen.GetPixelColor(100, 100));
        }

        [Fact]
        public async Task Issue10_ExplicitlyTypedGlobalMatchesSuffixedReferenceInSub()
        {
            const string source = @"
DEFINT A-Z
DIM Available AS STRING
Available = ""12789BCD""
CallSub
PRINT ""OUT="" + Available
END

SUB CallSub
SHARED Available AS STRING
   PRINT ""LEN="" + LTRIM$(STR$(LEN(Available$)))
   PRINT ""POS="" + LTRIM$(STR$(INSTR(Available$, ""C"")))
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("AVAIL_TEST.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("LEN=8", text);
            Assert.Contains("POS=7", text);
            Assert.Contains("OUT=12789BCD", text);
        }

        [Fact]
        public async Task Issue10_TorusLikeTileDraw_PaintsAndRetainsTilesInScreen12()
        {
            const string source = @"
DEFINT A-Z
CONST BACK = 0
SCREEN 12
WINDOW (-4, -4)-(4, 4)

Border = 15
TColor = 5
x1! = -1.5: y1! = 0
x2! = 0:    y2! = 1.5
x3! = 1.5:  y3! = 0
x4! = 0:    y4! = -1.5
xc! = 0:    yc! = 0

LINE (x1!, y1!)-(x2!, y2!), Border
LINE -(x3!, y3!), Border
LINE -(x4!, y4!), Border
LINE -(x1!, y1!), Border

IF POINT(xc!, yc!) <> Border THEN
   YU = PMAP(yc!, 1): YD = YU
   H = PMAP(1.5, 1): L = PMAP(-1.5, 1)
   IsUp = 0: IsDown = 0
   DO
      YU = YU - 1: YD = YD + 1
      IF NOT IsUp THEN
         IF POINT(xc!, PMAP(YU, 3)) = Border THEN IsUp = -1
      END IF
      IF NOT IsDown THEN
         IF POINT(xc!, PMAP(YD, 3)) = Border THEN IsDown = -1
      END IF
      IF IsUp AND IsDown THEN EXIT DO
   LOOP UNTIL (YD > L) AND (YU < H)
   IF IsUp AND IsDown THEN
      PRESET (xc!, yc!)
      PAINT STEP(0, 0), BACK, Border
      PAINT STEP(0, 0), TColor, Border
   END IF
END IF

Border = BACK
LINE (x1!, y1!)-(x2!, y2!), Border
LINE -(x3!, y3!), Border
LINE -(x4!, y4!), Border
LINE -(x1!, y1!), Border
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("TORUS_TILE.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);

            var frame = session.Screen.SnapshotGraphicsFrame(session.Config, includePixels: true, includePalette: false);
            int filledCount = frame.Pixels.Count(p => p == 5);
            Assert.True(filledCount > 1000, $"Expected painted diamond tile to retain >1000 pixels of color 5, got {filledCount}.");
        }

        [Fact]
        public async Task Issue10_SubStatic_PersistsImplicitLocalsAcrossCalls()
        {
            const string source = @"
DEFINT A-Z
FOR i = 1 TO 4
   Bump
NEXT i
END

SUB Bump STATIC
   Counter = Counter + 1
   PRINT LTRIM$(STR$(Counter));
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("STATIC_SUB.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Contains("1234", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task Issue10_PrintUsing_FormatsBracketsAndNumericWidths()
        {
            const string source = @"
DEFINT A-Z
mode = 12
PRINT USING ""[ ## ]""; mode
PRINT USING ""[ & ]""; ""YES""
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("USING_TEST.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("[ 12 ]", text);
            Assert.Contains("[ YES ]", text);
        }
    }
}
