using System;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class Issues16To17RegressionTests
    {
        [Fact]
        public async Task Issue16_SwapOnUdtArrayAndScalars_SwapsAllFieldsProperly()
        {
            const string source = @"
DEFINT A-Z
TYPE SortType
   Length AS INTEGER
   ColorVal AS INTEGER
   BarString AS STRING * 6
END TYPE
DIM A(1 TO 2) AS SortType
DIM S1 AS SortType, S2 AS SortType

A(1).Length = 10: A(1).ColorVal = 4: A(1).BarString = ""AA""
A(2).Length = 3:  A(2).ColorVal = 9: A(2).BarString = ""BBBBB""
SWAP A(1), A(2)
SWAP A(1), A(1)

S1.Length = 1: S1.BarString = ""ONE""
S2.Length = 2: S2.BarString = ""TWO""
SWAP S1, S2

PRINT ""A1="" + LTRIM$(STR$(A(1).Length)) + "":"" + RTRIM$(A(1).BarString) + "" A2="" + LTRIM$(STR$(A(2).Length)) + "":"" + RTRIM$(A(2).BarString)
PRINT ""S1="" + RTRIM$(S1.BarString) + "" S2="" + RTRIM$(S2.BarString)
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.LoadProgram("UDT_SWAP.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string text = session.Screen.SnapshotPlainText();
            Assert.Contains("A1=3:BBBBB A2=10:AA", text);
            Assert.Contains("S1=TWO S2=ONE", text);
        }

        [Fact]
        public async Task Issue17_DeepRecursiveSubInsideIf_CompletesWithoutStackOverflow()
        {
            const string source = @"
DEFINT A-Z
Total = 0
Recurse 300
PRINT ""DEPTH_OK="" + LTRIM$(STR$(Total))
END

SUB Recurse (N)
SHARED Total
   IF N > 0 THEN
      Total = Total + 1
      Recurse N - 1
   END IF
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("DEEP_REC.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.Contains("DEPTH_OK=300", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task Issue17_RunawayRecursion_ThrowsCatchableOutOfStackSpaceError()
        {
            const string source = @"
DEFINT A-Z
LoopForever 1
END

SUB LoopForever (N)
   IF N > 0 THEN
      LoopForever N + 1
   END IF
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("RUNAWAY_REC.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Error, session.Interpreter.Status);
            Assert.Contains("Out of stack space", session.Interpreter.ErrorMessage);
        }
    }
}
