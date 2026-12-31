using System;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    /// <summary>
    /// Regression tests for Issue #24: GOSUB targeting labels nested inside control-flow
    /// blocks (such as CHANCE: inside DO / SELECT CASE in MS.BAS) must resolve instead of
    /// throwing "GOSUB target label not found" and triggering an active ON ERROR handler.
    /// </summary>
    public class Issue24RegressionTests
    {
        [Fact]
        public async Task Gosub_InsideSelectCaseAndDoLoop_WithActiveOnError_ExecutesNestedLabelAndSkipsBigOops()
        {
            const string source = @"
ON ERROR GOTO BIGOOPS
DIM SHARED OUT$, CHECKDUCKP
OUT$ = """"
CHECKDUCKP = 0
A$ = ""s""
D$ = ""s""
DONE = 0
DO
  SELECT CASE A$
    CASE ""x""
      OUT$ = OUT$ + ""X""
SKIP2:
      DONE = 1
    CASE IS = D$
      GOSUB CHANCE
      GOTO SKIP2
CHANCE:
      CHECKDUCKP = 1
      OUT$ = OUT$ + ""CHANCE""
      RETURN
    CASE ELSE
      DONE = 1
  END SELECT
LOOP UNTIL DONE = 1
PRINT OUT$; CHECKDUCKP
END
BIGOOPS:
PRINT ""BIGOOPS""
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("GOSUB_CHANCE.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("CHANCE", text);
            Assert.Contains("1", text);
            Assert.DoesNotContain("BIGOOPS", text);
        }

        [Fact]
        public async Task Gosub_CrossSelectCaseBranchFromForLoop_ExecutesNestedLabelAndReturns()
        {
            const string source = @"
ON ERROR GOTO FAIL
DIM SHARED LOG$
LOG$ = """"
A$ = ""GO""
DO
  SELECT CASE A$
    CASE ""DUCK""
      LOG$ = LOG$ + ""BAD""
CHANCE:
      LOG$ = LOG$ + ""D""
      RETURN
    CASE ""GO""
      FOR I = 1 TO 2
        GOSUB CHANCE
      NEXT I
      EXIT DO
  END SELECT
LOOP
PRINT LOG$
END
FAIL:
PRINT ""FAIL""
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("GOSUB_CROSSCASE.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("DD", text);
            Assert.DoesNotContain("BAD", text);
            Assert.DoesNotContain("FAIL", text);
        }

        [Fact]
        public async Task OnGosub_And_SameNameSub_ResolveNestedLabelBeforeSub()
        {
            const string source = @"
DECLARE SUB NESTED ()
DIM SHARED LOG$
LOG$ = """"
X = 1
ON X GOSUB NESTED
GOSUB NESTED
CALL NESTED
PRINT LOG$
END
IF 0 = 1 THEN
NESTED:
  LOG$ = LOG$ + ""L""
  RETURN
END IF
SUB NESTED
  LOG$ = LOG$ + ""S""
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("ONGOSUB_NESTED.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("LLS", text);
        }
    }
}
