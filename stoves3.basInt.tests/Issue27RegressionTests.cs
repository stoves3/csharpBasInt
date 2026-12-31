using System;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    /// <summary>
    /// Regression tests for Issue #27: Support for Alt+# character codes (0-255),
    /// ensuring CP437 byte-to-character mapping matches QBasic CHR$() and ASC(),
    /// while preserving existing Alt+letter scan-code behavior.
    /// </summary>
    public class Issue27RegressionTests
    {
        [Fact]
        public async Task SendCharCode_244_MatchesSelectCaseChr244AndAsc244()
        {
            const string source = @"
DIM A$
DO
  A$ = INKEY$
LOOP UNTIL A$ <> """"
SELECT CASE A$
  CASE IS = CHR$(244)
    PRINT ""MATCH244:""; ASC(A$)
  CASE ELSE
    PRINT ""MISS:""; ASC(A$)
END SELECT
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("ALT244.BAS", source);
            session.SendCharCode(244);

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("MATCH244: 244", text);
        }

        [Fact]
        public async Task SendCharCode_255_MatchesChr255AndAsc255()
        {
            const string source = @"
DIM A$
DO
  A$ = INKEY$
LOOP UNTIL A$ <> """"
IF A$ = CHR$(255) THEN
  PRINT ""MATCH255:""; ASC(A$)
ELSE
  PRINT ""MISS:""; ASC(A$)
END IF
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("ALT255.BAS", source);
            session.SendCharCode(255);

            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("MATCH255: 255", text);
        }

        [Fact]
        public void SendCharCode_WrapsModulo256()
        {
            using var session = new WebQBasicSession(new ExportArchiveStore());

            session.SendCharCode(256);
            session.SendCharCode(500);
            session.SendCharCode(-1);

            Assert.Equal("\0", session.PollKey());
            Assert.Equal(Cp437.ByteToUnicode(244).ToString(), session.PollKey());
            Assert.Equal(Cp437.ByteToUnicode(255).ToString(), session.PollKey());
        }

        [Fact]
        public async Task SendCharCode_244_DuringLineInput_AppendsChr244()
        {
            const string source = @"
LINE INPUT A$
IF A$ = ""X"" + CHR$(244) + ""Y"" THEN
  PRINT ""LINE_OK:"" ; LEN(A$)
ELSE
  PRINT ""LINE_BAD:"" ; LEN(A$)
END IF
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("LINEALT244.BAS", source);

            var runTask = session.Interpreter.RunAsync(CancellationToken.None);

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!session.IsWaitingForLineInput && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }
            Assert.True(session.IsWaitingForLineInput, "Program did not enter LINE INPUT wait state.");

            session.SendKey("X");
            session.SendCharCode(244);
            session.SendKey("Y");
            session.SendKey("Enter");

            await runTask;

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("LINE_OK: 3", text);
        }

        [Fact]
        public void SendKeyWithModifiers_AltLetter_PreservesScanCode()
        {
            using var session = new WebQBasicSession(new ExportArchiveStore());

            session.SendKeyWithModifiers("Q", altKey: true);

            Assert.Equal("\0\x10", session.PollKey());
        }
    }
}
