using System;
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
    /// Regression tests for Issue #23: labels and SUB/FUNCTION procedures sharing the same name
    /// (e.g., BRIDGE: vs SUB BRIDGE in MS.BAS).
    /// </summary>
    public class Issue23RegressionTests
    {
        [Fact]
        public async Task Goto_WithSameNameAsSub_JumpsToLabelNotSub_WhileStandaloneCallInvokesSub()
        {
            const string source = @"DECLARE SUB BRIDGE ()
DIM SHARED HIT$
HIT$ = """"
DO
  A$ = ""G""
  SELECT CASE A$
    CASE ""G""
      IF 1 = 1 THEN GOTO BRIDGE
  END SELECT
LOOP
HIT$ = HIT$ + ""SKIP""
BRIDGE:
HIT$ = HIT$ + ""LBL""
BRIDGE
CALL BRIDGE
PRINT HIT$
END
SUB BRIDGE
  HIT$ = HIT$ + ""-SUB""
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("BRIDGE_TEST.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);

            var text = session.Screen.SnapshotPlainText();
            Assert.Contains("LBL-SUB-SUB", text);
            Assert.DoesNotContain("SKIP", text);
        }

        [Fact]
        public async Task Gosub_WithSameNameAsSub_JumpsToLabelNotSub()
        {
            const string source = @"DECLARE SUB BRIDGE ()
DIM SHARED HIT$
HIT$ = """"
GOSUB BRIDGE
PRINT HIT$
END
BRIDGE:
HIT$ = HIT$ + ""LBL""
RETURN
SUB BRIDGE
  HIT$ = HIT$ + ""SUB""
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("GOSUB_BRIDGE.BAS", source);
            await session.Interpreter.RunAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(session.Interpreter.ErrorMessage), session.Interpreter.ErrorMessage);
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.Contains("LBL", session.Screen.SnapshotPlainText());
            Assert.DoesNotContain("SUB", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public void SameLineLabel_WithJumpTarget_ParsesAsLabel_WhileUntargetedSubCallRemainsCall()
        {
            const string source = @"DECLARE SUB BRIDGE ()
DECLARE SUB MYSUB ()
GOTO BRIDGE
BRIDGE: PRINT ""IN_LABEL""
MYSUB: X = 1
END
SUB BRIDGE
END SUB
SUB MYSUB
END SUB
";
            var program = QBasicParser.Parse(source, "SAMELINE.BAS");

            Assert.True(program.LabelLines.ContainsKey("BRIDGE"));
            Assert.Equal(new[] { 4 }, program.LabelLines["BRIDGE"]);
            Assert.Contains(program.MainStatements, s => s is LabelStmt l && l.LabelName == "BRIDGE");

            // MYSUB is a declared SUB with no jump targeting it, so MYSUB: X = 1 remains a CallStmt
            Assert.False(program.LabelLines.ContainsKey("MYSUB"));
            Assert.Contains(program.MainStatements, s => s is CallStmt c && c.ProcedureName == "MYSUB");
        }

        [Fact]
        public void Transpiler_EmitsDistinctLabelAndSub_ForSameName()
        {
            const string source = @"DECLARE SUB BRIDGE ()
GOTO BRIDGE
END
BRIDGE:
BRIDGE
END
SUB BRIDGE
END SUB
";
            var program = QBasicParser.Parse(source, "TRANSPILE_BRIDGE.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(program);

            Assert.Contains("goto LBL_BRIDGE;", transpiled.CSharpCode);
            Assert.Contains("LBL_BRIDGE:", transpiled.CSharpCode);
            Assert.Contains("BRIDGE();", transpiled.CSharpCode);
            Assert.Contains("private void BRIDGE()", transpiled.CSharpCode);
        }

        [Fact]
        public void HelpCatalog_And_AstReferences_SeparateLabelFromSameNamedSub()
        {
            // Line numbers are 1-based:
            //  1: DECLARE SUB BRIDGE ()
            //  2: IF CHEAT = 1 THEN GOTO BRIDGE
            //  3: ON X GOTO OTHER, BRIDGE
            //  4: END
            //  5: OTHER:
            //  6: BRIDGE:
            //  7: BRIDGE
            //  8: CALL BRIDGE
            //  9: END
            // 10: SUB BRIDGE
            // 11: END SUB
            const string source =
                "DECLARE SUB BRIDGE ()\n" +
                "IF CHEAT = 1 THEN GOTO BRIDGE\n" +
                "ON X GOTO OTHER, BRIDGE\n" +
                "END\n" +
                "OTHER:\n" +
                "BRIDGE:\n" +
                "BRIDGE\n" +
                "CALL BRIDGE\n" +
                "END\n" +
                "SUB BRIDGE\n" +
                "END SUB\n";

            var program = QBasicParser.Parse(source, "MS_MINI.BAS");

            // AST references must not conflate label and SUB
            Assert.Equal(new[] { 6 }, program.LabelLines["BRIDGE"]);
            Assert.Equal(new[] { 2, 3 }, program.GetLabelReferences("BRIDGE", 6));
            Assert.Equal(new[] { 7, 8 }, program.GetProcedureReferences("BRIDGE"));

            QBasicToken TokenAt(int lineNo, bool lastOccurrence = false)
            {
                var matches = QBasicLexer.TokenizeLine(program.SourceLines[lineNo - 1], lineNo)
                    .Where(t => t.UpperText == "BRIDGE")
                    .ToList();
                Assert.NotEmpty(matches);
                return lastOccurrence ? matches.Last() : matches.First();
            }

            // Label definition (line 6: BRIDGE:)
            var defLabelHelp = QBasicHelpCatalog.DescribeToken(TokenAt(6), program);
            Assert.Equal("Label: BRIDGE", defLabelHelp.Term);
            Assert.Contains("defined at line 6", defLabelHelp.Summary);
            Assert.Contains("Referenced 2 times", defLabelHelp.Summary);
            Assert.Contains("line 2", defLabelHelp.Summary);
            Assert.Contains("line 3", defLabelHelp.Summary);
            Assert.DoesNotContain("line 7", defLabelHelp.Summary);
            Assert.DoesNotContain("line 8", defLabelHelp.Summary);
            Assert.Equal("Used at: line 2, line 3", defLabelHelp.RuntimeHint);

            // GOTO BRIDGE (line 2)
            var gotoHelp = QBasicHelpCatalog.DescribeToken(TokenAt(2), program);
            Assert.Equal("Label: BRIDGE", gotoHelp.Term);
            Assert.Contains("defined at line 6", gotoHelp.Summary);
            Assert.Equal("Jump to line 6", gotoHelp.RuntimeHint);

            // ON X GOTO OTHER, BRIDGE (line 3)
            var onGotoHelp = QBasicHelpCatalog.DescribeToken(TokenAt(3), program);
            Assert.Equal("Label: BRIDGE", onGotoHelp.Term);
            Assert.Contains("defined at line 6", onGotoHelp.Summary);
            Assert.Equal("Jump to line 6", onGotoHelp.RuntimeHint);

            // DECLARE SUB BRIDGE () (line 1)
            var declHelp = QBasicHelpCatalog.DescribeToken(TokenAt(1), program);
            Assert.Equal("SUB BRIDGE", declHelp.Term);
            Assert.Contains("lines 10-11", declHelp.Summary);
            Assert.Contains("Called 2 times", declHelp.Summary);
            Assert.Contains("line 7", declHelp.Summary);
            Assert.Contains("line 8", declHelp.Summary);
            Assert.DoesNotContain("line 2", declHelp.Summary);
            Assert.DoesNotContain("line 6", declHelp.Summary);
            Assert.Equal("Called at: line 7, line 8", declHelp.RuntimeHint);

            // Standalone SUB call (line 7: BRIDGE)
            var callHelp = QBasicHelpCatalog.DescribeToken(TokenAt(7), program);
            Assert.Equal("SUB BRIDGE", callHelp.Term);
            Assert.Contains("lines 10-11", callHelp.Summary);
            Assert.Equal("Jump to line 10", callHelp.RuntimeHint);

            // Explicit CALL BRIDGE (line 8)
            var explicitCallHelp = QBasicHelpCatalog.DescribeToken(TokenAt(8), program);
            Assert.Equal("SUB BRIDGE", explicitCallHelp.Term);
            Assert.Contains("lines 10-11", explicitCallHelp.Summary);
            Assert.Equal("Jump to line 10", explicitCallHelp.RuntimeHint);

            // SUB definition (line 10: SUB BRIDGE)
            var subDefHelp = QBasicHelpCatalog.DescribeToken(TokenAt(10), program);
            Assert.Equal("SUB BRIDGE", subDefHelp.Term);
            Assert.Contains("lines 10-11", subDefHelp.Summary);
            Assert.Equal("Called at: line 7, line 8", subDefHelp.RuntimeHint);
        }

        [Fact]
        public void HelpCatalog_GotoMissingLabel_DoesNotFallBackToSameNamedSub()
        {
            const string source =
                "DECLARE SUB BRIDGE ()\n" +
                "GOTO BRIDGE\n" +
                "SUB BRIDGE\n" +
                "END SUB\n";

            var program = QBasicParser.Parse(source, "MISSING_LABEL.BAS");
            var tok = QBasicLexer.TokenizeLine(program.SourceLines[1], 2)
                .First(t => t.UpperText == "BRIDGE");

            var help = QBasicHelpCatalog.DescribeToken(tok, program);
            Assert.NotEqual("SUB BRIDGE", help.Term);
        }
    }
}
