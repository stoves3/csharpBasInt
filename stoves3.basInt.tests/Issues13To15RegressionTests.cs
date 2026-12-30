using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issues13To15RegressionTests
    {
        [Fact]
        public async Task Issue13_UdtFixedLengthString_PadsWithSpacesAndOverwritesLongerText()
        {
            const string source = @"
DEFINT A-Z
TYPE SortType
   Length AS INTEGER
   ColorVal AS INTEGER
   BarString AS STRING * 12
END TYPE
DIM A(1 TO 2) AS SortType
A(1).BarString = STRING$(10, ""X"")
A(2).BarString = STRING$(3, ""Y"")
LOCATE 1, 1: PRINT A(1).BarString;
LOCATE 1, 1: PRINT A(2).BarString;
PRINT ""|LEN="" + LTRIM$(STR$(LEN(A(2).BarString)))
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("UDT_FIXED.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);

            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("YYY         |LEN=12", text);
            Assert.DoesNotContain("XXXXXXX", text);
        }

        [Fact]
        public async Task Issue14_EmptyDoLoop_ObeysLiveCpuSpeedPacingAndPause()
        {
            const string source = @"
FOR I = 1 TO 1
   DO
   LOOP UNTIL 1 = 0
NEXT I
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.IbmPcXt8088; // 260 SPS
            session.LoadProgram("EMPTY_DO.BAS", source);

            using var cts = new CancellationTokenSource();
            var runTask = session.Interpreter.RunAsync(cts.Token);
            await Task.Delay(180);
            long opsSlow = session.GetTelemetry().InstructionsExecuted;
            Assert.True(opsSlow > 0 && opsSlow < 2000, $"Expected 8088-paced empty DO loop (<2000 ops in 180ms), got {opsSlow}.");

            // Switch to Turbo mid-run without restarting
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            await Task.Delay(250);
            long opsAfterTurbo = session.GetTelemetry().InstructionsExecuted - opsSlow;
            Assert.True(opsAfterTurbo > opsSlow * 5, $"Expected Turbo speed switch mid-loop to accelerate ops significantly ({opsSlow} -> {opsAfterTurbo}).");

            cts.Cancel();
            try { await runTask; } catch (OperationCanceledException) { }
        }

        [Fact]
        public async Task Issue15_OnBranchGotoAndGosub_DispatchesComputedTargetsAndIgnoresOutOfRange()
        {
            const string source = @"
X = 2: GOSUB 100
X = 99: GOSUB 100
ON 3 GOTO 201, 202, 203
PRINT ""BAD""
END
100 ON X GOSUB 110, 120
RETURN
110 PRINT ""G1 "";: RETURN
120 PRINT ""G2 "";: RETURN
201 PRINT ""T1"": END
202 PRINT ""T2"": END
203 PRINT ""T3"": END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("ON_BRANCH.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Contains("G2 T3", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task Issue15_KeyStatementsAndOnKeyGosub_TrapArrowAndSpaceKeys()
        {
            const string source = @"
KEY OFF
KEY 16, CHR$(0) + CHR$(&H39): KEY(16) ON: ON KEY(16) GOSUB 160
KEY(11) ON: ON KEY(11) GOSUB 180
MY = 0: BA = 0
WHILE MY = 0 OR BA = 0
WEND
PRINT ""MY="" + LTRIM$(STR$(MY)) + "" BA="" + LTRIM$(STR$(BA))
END
160 BA = BA + 1: RETURN
180 MY = MY - 1: RETURN
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("ON_KEY.BAS", source);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var runTask = session.Interpreter.RunAsync(cts.Token);
            await Task.Delay(50);
            session.SendKey("ArrowUp");
            session.SendKey(" ");
            await runTask;

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.Contains("MY=-1 BA=1", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task UploadMountOnly_AddsBasToCatalogWithoutSwitchingActiveProgram()
        {
            var store = new ExportArchiveStore();
            using var session = new WebQBasicSession(store);
            session.LoadProgram("FIRST.BAS", "PRINT \"FIRST\"\nEND\n");
            string initialName = session.ActiveCatalogEntry?.FileName;
            Assert.Equal("FIRST.BAS", initialName);

            var uploads = new List<RawUploadedFile>
            {
                new RawUploadedFile
                {
                    FileName = "EXTRA.BAS",
                    Bytes = Encoding.ASCII.GetBytes("PRINT \"EXTRA\"\nEND\n")
                },
                new RawUploadedFile
                {
                    FileName = "NOTES.TXT",
                    Bytes = Encoding.ASCII.GetBytes("hello vfs")
                }
            };

            await session.ImportUploadedFilesAsync(uploads, activatePrimary: false);

            Assert.Equal("FIRST.BAS", session.ActiveCatalogEntry?.FileName);
            Assert.Contains(session.ProgramCatalog, p => p.FileName.Equals("EXTRA.BAS", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(session.FileSystem.GetAllFiles(), f => f.FileName.Equals("NOTES.TXT", StringComparison.OrdinalIgnoreCase));
        }
    }
}
