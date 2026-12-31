using System;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    /// <summary>
    /// Tests for live scalar variable editing (SINGLE/DOUBLE/INTEGER/LONG/STRING)
    /// and paused "Set Next Line to Execute" debugger navigation.
    /// </summary>
    public class DebuggerFeaturesTests
    {
        private static async Task WaitUntilPausedAtAsync(WebQBasicSession session, int timeoutMs = 4000)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                if (session.Interpreter.Status == ExecutionStatus.Paused)
                    return;
                await Task.Delay(10);
            }
            Assert.Equal(ExecutionStatus.Paused, session.Interpreter.Status);
        }

        [Fact]
        public async Task TrySetLiveVariable_UpdatesNumericAndStringTypes_WithValidation()
        {
            const string source = @"
S! = 1.5
D# = 2.25
I% = 10
L& = 1000
T$ = ""HI""
PRINT S!; D#; I%; L&; T$
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("EDIT_VARS.BAS", source);
            session.Interpreter.ToggleBreakpoint(7); // PRINT line

            var runTask = session.Interpreter.RunAsync(CancellationToken.None);
            await WaitUntilPausedAtAsync(session);

            Assert.True(session.TrySetLiveVariable("S!", "SHARED / MAIN", "7.25", out var err), err);
            Assert.True(session.TrySetLiveVariable("D#", "SHARED / MAIN", "9.5", out err), err);
            Assert.True(session.TrySetLiveVariable("I%", "SHARED / MAIN", "&H1A", out err), err); // 26
            Assert.True(session.TrySetLiveVariable("L&", "SHARED / MAIN", "50000", out err), err);
            Assert.True(session.TrySetLiveVariable("T$", "SHARED / MAIN", "OK", out err), err);

            // Validation errors leave values intact
            Assert.False(session.TrySetLiveVariable("S!", "SHARED / MAIN", "not_a_number", out var badSingleErr));
            Assert.False(string.IsNullOrEmpty(badSingleErr));
            Assert.False(session.TrySetLiveVariable("I%", "SHARED / MAIN", "40000", out var badIntErr));
            Assert.False(string.IsNullOrEmpty(badIntErr));

            session.Interpreter.Resume();
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string screen = session.Screen.SnapshotPlainText();
            Assert.Contains("7.25", screen);
            Assert.Contains("9.5", screen);
            Assert.Contains("26", screen);
            Assert.Contains("50000", screen);
            Assert.Contains("OK", screen);
        }

        [Fact]
        public async Task TrySetLiveVariable_UpdatesLocalVariableInsideSub()
        {
            const string source = @"
CALL TESTSUB
END
SUB TESTSUB
  LOCALX! = 3.0
  PRINT LOCALX!
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("LOCAL_VAR.BAS", source);
            session.Interpreter.ToggleBreakpoint(6); // PRINT LOCALX!

            var runTask = session.Interpreter.RunAsync(CancellationToken.None);
            await WaitUntilPausedAtAsync(session);

            Assert.True(session.TrySetLiveVariable("LOCALX!", "LOCAL (TESTSUB)", "42.5", out var err), err);
            session.Interpreter.Resume();
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.Contains("42.5", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task TrySetNextLine_ForwardAndBackward_SyncsBasAndCSharpLines_AndExecutesTargetOnStep()
        {
            const string source = @"X = 1
X = 2
X = 3
X = 4
PRINT X
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("SET_NEXT_LINE.BAS", source);
            session.Interpreter.ToggleBreakpoint(2); // X = 2

            var runTask = session.Interpreter.RunAsync(CancellationToken.None);
            await WaitUntilPausedAtAsync(session);
            Assert.Equal(2, session.Interpreter.CurrentBasLine);

            // Jump forward from line 2 (X = 2) to line 4 (X = 4), skipping line 3 (X = 3)
            Assert.True(session.TrySetNextExecutionLine(4, out int resolved, out var err), err);
            Assert.Equal(4, resolved);
            Assert.Equal(4, session.Interpreter.CurrentBasLine);
            Assert.Equal(session.Interpreter.CurrentCSharpLine, session.Interpreter.CaptureTelemetry().CurrentCSharpLine);
            Assert.True(session.Interpreter.CurrentCSharpLine > 0);

            // Step should execute line 4 (X = 4) and pause on line 5 (PRINT X)
            session.Interpreter.StepOver();
            await Task.Delay(100);
            await WaitUntilPausedAtAsync(session);
            Assert.Equal(5, session.Interpreter.CurrentBasLine);

            var snap = session.Interpreter.CaptureTelemetry();
            var xVar = Assert.Single(snap.Variables, v => v.Name == "X");
            Assert.Equal("4", xVar.ValueDisplay);

            // Jump backward to line 3 (X = 3), then resume -> executes line 3, 4, 5
            Assert.True(session.TrySetNextExecutionLine(3, out resolved, out err), err);
            Assert.Equal(3, resolved);
            Assert.Equal(3, session.Interpreter.CurrentBasLine);

            session.Interpreter.Resume();
            await runTask;
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            Assert.Contains("4", session.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task TrySetNextLine_FromInsideLoopToTopLevel_AndSnapCommentLine_AndRejectWhenNotPaused()
        {
            const string source = @"OUT$ = """"
FOR I = 1 TO 5
  OUT$ = OUT$ + ""L""
NEXT I
' comment before done
DONE:
OUT$ = OUT$ + ""D""
PRINT OUT$
END
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("SET_NEXT_LOOP.BAS", source);

            // Cannot set next line when not paused
            Assert.False(session.TrySetNextExecutionLine(7, out _, out var notPausedErr));
            Assert.False(string.IsNullOrEmpty(notPausedErr));

            session.Interpreter.ToggleBreakpoint(3); // OUT$ = OUT$ + "L"
            var runTask = session.Interpreter.RunAsync(CancellationToken.None);
            await WaitUntilPausedAtAsync(session);

            // Clicking comment line 5 snaps forward to executable line 7 (skipping label line 6)
            Assert.True(session.TrySetNextExecutionLine(5, out int resolved, out var err), err);
            Assert.Equal(7, resolved);
            Assert.Equal(7, session.Interpreter.CurrentBasLine);

            // Also verify setting a breakpoint on line 7 does NOT stall Resume after jumping to line 7
            session.Interpreter.ToggleBreakpoint(7);
            session.Interpreter.Resume();
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
            string screen = session.Screen.SnapshotPlainText();
            Assert.Contains("D", screen);
            Assert.DoesNotContain("L", screen);
        }

        [Fact]
        public async Task TrySetNextLine_RejectsLineOutsideCurrentSub()
        {
            const string source = @"CALL MYSUB
END
SUB MYSUB
  A = 1
  PRINT A
END SUB
";
            using var session = new WebQBasicSession(new ExportArchiveStore());
            session.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            session.LoadProgram("SET_NEXT_SUB.BAS", source);
            session.Interpreter.ToggleBreakpoint(4); // A = 1 inside MYSUB

            var runTask = session.Interpreter.RunAsync(CancellationToken.None);
            await WaitUntilPausedAtAsync(session);

            // Line 1 is in MAIN, outside MYSUB -> must be rejected cleanly
            Assert.False(session.TrySetNextExecutionLine(1, out _, out var err));
            Assert.Contains("outside the current SUB MYSUB", err);

            session.Interpreter.Resume();
            await runTask;
            Assert.Equal(ExecutionStatus.Completed, session.Interpreter.Status);
        }
    }
}
