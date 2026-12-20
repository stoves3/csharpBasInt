using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.sourceSample;
using Xunit;

namespace stoves3.basInt.tests
{
    public class ScriptedTestHost : IQBasicHost
    {
        public VirtualScreenBuffer Screen { get; } = new(80, 25);
        public VirtualFileSystem FileSystem { get; } = new();
        public SystemConfig Config { get; } = new()
        {
            CpuProfileId = CpuProfileId.ModernTurbo,
            AuthenticSleepTiming = false,
            PcSpeakerEnabled = true
        };
        public PcSpeakerState Speaker { get; } = new();

        private readonly ConcurrentQueue<string> _keys = new();
        private readonly ConcurrentQueue<string> _lines = new();
        public List<SpeakerToneEvent> PlayedTones { get; } = new();
        public List<string> ScreenSnapshots { get; } = new();

        public void EnqueueKeys(params string[] keys)
        {
            foreach (var k in keys) _keys.Enqueue(k);
        }

        public void EnqueueLine(string line) => _lines.Enqueue(line);

        public string PollKey() => _keys.TryDequeue(out var k) ? k : string.Empty;
        public bool HasPendingKey() => !_keys.IsEmpty;

        public Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            if (_lines.TryDequeue(out var line))
            {
                Screen.WriteText(line, appendNewLine: true);
                return Task.FromResult(line);
            }
            return Task.FromResult("ARTHUR");
        }

        public Task PlaySpeakerToneAsync(SpeakerToneEvent tone, CancellationToken cancellationToken)
        {
            PlayedTones.Add(tone);
            return Task.CompletedTask;
        }

        public void LogEvent(string message) { }
    }

    public class QBasicEngineTests
    {
        [Fact]
        public void CrazyKnight_DecodesCp437BoxDrawingArt()
        {
            string source = SamplePrograms.LoadCrazyKnightSource();
            Assert.Contains("STEPHEN MCKISIC PRESENTS:", source);
            Assert.Contains("┌─────┐", source);
            Assert.Contains("│ ≈≈≈ │", source);
            Assert.Contains("└──┬──┘", source);
        }

        [Fact]
        public void CrazyKnight_ParsesAll965LinesWithZeroWarnings()
        {
            string source = SamplePrograms.LoadCrazyKnightSource();
            var prog = QBasicParser.Parse(source, "CRAZYKNT.BAS");

            Assert.Empty(prog.ParseWarnings);
            Assert.True(prog.MainStatements.Count > 100);
            Assert.True(prog.Procedures.Count >= 28);
            Assert.Contains("MAINMENU", prog.Procedures.Keys);
            Assert.Contains("WINGAME", prog.Procedures.Keys);
            Assert.Contains("CREDITS", prog.Procedures.Keys);
            Assert.Contains("MUSIC", prog.Procedures.Keys);
        }

        [Fact]
        public void MmlParser_ParsesCrazyKnightVictoryMusic()
        {
            string tune = "O2B-3B-16B-16B-16B-16B-8A-16B-3B-16B-16B-16B-16B-8A-16B-3B-16B-16B-16B-16B-16F16F16F16F16F16F16F16F16F16F16F16B-6F4B-9B-16O3C16D16E-16F3F9F12G16A-16B-3B-9B-16A-16G-16A-9G-12F3F9E-8E-16F16G-3F9E-8D-12D-16E-16F3E-9D-8C12C16D-16E-3G-6F12P32O2B-16B-16B-16P32B-16B-16B-6P32O1B-3";
            int oct = 4, len = 4, tempo = 120;
            double art = 0.875;

            var tones = MmlParser.Parse(tune, ref oct, ref len, ref tempo, ref art);

            Assert.True(tones.Count >= 65);
            Assert.Contains(tones, t => !t.IsPause && t.FrequencyHz > 80 && t.FrequencyHz < 1200);
            Assert.Contains(tones, t => t.IsPause);
        }

        [Fact]
        public async Task CrazyKnight_FullWinningPlaythrough_Reaches210PointsAndPlaysMusic()
        {
            string source = SamplePrograms.LoadCrazyKnightSource();
            var prog = QBasicParser.Parse(source, "CRAZYKNT.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);
            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host, transpiled.BasToCSharpLineMap);

            // Feed complete winning playthrough asynchronously based on screen prompts!
            host.EnqueueLine("SIR TEST");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

            var runTask = interp.RunAsync(cts.Token);

            // Drive the adventure step-by-step reacting to CRT screen content
            var steps = new (string WaitFor, string KeyToSend)[]
            {
                ("1. PLAY GAME", "1"),
                ("LOYAL KNIGHT", "Y"),
                ("PRESS < S P A C E B A R >", " "),
                ("Bomb shop to the right", "2"),          // Fork -> Right (Bomb shop)
                ("4. Buy bombs", "4"),                    // Buy bombs (+10)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after YOU GOT SOME BOMBS
                ("2. Walk to the cliff", "2"),            // Right -> Cliff
                ("5. Jump off the cliff", "5"),           // Jump -> Puff gives Snake-Be-Gone (+10)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after Puff
                ("2. Follow the path to the left", "2"),  // Cliff -> Snakehole
                ("6. Pour SNAKE-BE-GONE", "6"),           // Pour bottle
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after loud hiss
                ("5. Stick your head in the hole", "5"),  // Get oil lamp (+20)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after oil lamp
                ("4. Go to the sword in the stone", "4"), // Snakehole -> Left
                ("5. Blow up the rock with bombs", "5"),  // Blow up rock -> Sword (+10)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after sword
                ("2. Continue on down the path", "2"),    // Left -> Snakehole
                ("2. Continue on to the witch's castle", "2"), // Snakehole -> Outside Castle
                ("5. Drink the stuff", "5"),              // Drink lamp -> Lower drawbridge (+10)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after drawbridge
                ("4. Enter the castle!", "4"),            // Enter castle -> Inside Castle
                ("2. Duck.", "2"),                        // Duck -> Knock out Madam Mahem (+50)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar after witch knockout
                ("4. Cut the ropes with your sword", "4"),// Cut Princess free (+100 -> 210!)
                ("PRESS < S P A C E B A R >", " "),       // Spacebar -> WinGame + Music!
                ("PRESS < S P A C E B A R >", " ")        // Spacebar -> Credits -> END
            };

            foreach (var (waitFor, key) in steps)
            {
                bool matched = await WaitForScreenTextAsync(host.Screen, waitFor, TimeSpan.FromSeconds(5));
                Assert.True(matched, $"Expected CRT text '{waitFor}'. Actual screen:\n{host.Screen.SnapshotPlainText()}");
                // Small settle so program reaches INKEY$ loop
                await Task.Delay(25);
                host.EnqueueKeys(key);
            }

            await runTask;

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var telemetry = interp.CaptureTelemetry();
            var scoreVar = telemetry.Variables.FirstOrDefault(v => v.Name == "S");
            Assert.NotNull(scoreVar);
            Assert.Equal("210", scoreVar.ValueDisplay);
            Assert.True(host.PlayedTones.Count >= 60, "Expected victory music and credits pauses to play on PC Speaker.");
        }

        [Fact]
        public async Task Interpreter_PauseAndSingleStep_TracksExactBasAndCSharpLines()
        {
            string bas = @"CLS
A = 10
B = 20
C = A + B
PRINT C
END";
            var prog = QBasicParser.Parse(bas, "STEP.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);
            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host, transpiled.BasToCSharpLineMap);

            interp.ToggleBreakpoint(3); // Break on B = 20
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var runTask = interp.RunAsync(cts.Token);

            // Wait until paused at line 3
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (interp.Status != ExecutionStatus.Paused && DateTime.UtcNow < deadline)
                await Task.Delay(15);

            Assert.Equal(ExecutionStatus.Paused, interp.Status);
            Assert.Equal(3, interp.CurrentBasLine);
            Assert.True(interp.CurrentCSharpLine > 0);

            var snap = interp.CaptureTelemetry();
            Assert.Equal("10", snap.Variables.First(v => v.Name == "A").ValueDisplay);

            // Single-step to line 4
            interp.StepOver();
            await Task.Delay(80);
            Assert.Equal(ExecutionStatus.Paused, interp.Status);
            Assert.Equal(4, interp.CurrentBasLine);

            // Resume to completion
            interp.Resume();
            await runTask;
            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Contains("30", host.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task VirtualFileSystem_OpenPrintInputEof_WorksAcrossConfiguredDrives()
        {
            var host = new ScriptedTestHost();
            host.FileSystem.MountDrive('E', "TEST_DATA", VirtualDriveType.RamDisk, 1024 * 1024);

            string bas = @"OPEN ""E:\SCORES.DAT"" FOR OUTPUT AS #1
PRINT #1, ""KNIGHT_ONE""
PRINT #1, 210
CLOSE #1
OPEN ""E:\SCORES.DAT"" FOR INPUT AS #1
LINE INPUT #1, HERO$
INPUT #1, PTS
CLOSE #1
PRINT HERO$; ""=""; PTS
END";
            var prog = QBasicParser.Parse(bas, "DISK.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.True(host.FileSystem.TryGetFile("E:\\SCORES.DAT", out var file));
            Assert.True(file.Content.Length > 0);
            Assert.Contains("KNIGHT_ONE= 210", host.Screen.SnapshotPlainText());
        }

        [Fact]
        public void ConsoleAppExporter_CrazyKnightExport_CompilesCleanlyWithDotnetBuild()
        {
            string source = SamplePrograms.LoadCrazyKnightSource();
            var prog = QBasicParser.Parse(source, "CRAZYKNT.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);
            var vfs = new VirtualFileSystem();
            vfs.WriteTextFile("D:\\ASSETS\\MAP.DAT", "CASTLE_MAP_V1", "Data");

            string tempDir = Path.Combine(Path.GetTempPath(), "csharpBasInt_export_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                ConsoleAppExporter.ExportToDirectory(tempDir, prog, transpiled, vfs);

                Assert.True(File.Exists(Path.Combine(tempDir, "CRAZYKNT.csproj")));
                Assert.True(File.Exists(Path.Combine(tempDir, "CRAZYKNT.cs")));
                Assert.True(File.Exists(Path.Combine(tempDir, "Program.cs")));
                Assert.True(File.Exists(Path.Combine(tempDir, "QBasicProgramBase.cs")));
                Assert.True(File.Exists(Path.Combine(tempDir, "drives", "D", "ASSETS", "MAP.DAT")));

                var psi = new ProcessStartInfo("dotnet", "build --nologo")
                {
                    WorkingDirectory = tempDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(30000);

                Assert.True(proc.ExitCode == 0, $"Exported C# Console App failed to compile!\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void QBasicHelpCatalog_DescribesKeywordsVariablesAndCp437Strings()
        {
            var prog = QBasicParser.Parse(SamplePrograms.LoadCrazyKnightSource(), "CRAZYKNT.BAS");
            var lineTokens = QBasicLexer.TokenizeLine("COLOR 26: PRINT \"┌──┐\": MAINMENU", 1);

            var colorHelp = QBasicHelpCatalog.DescribeToken(lineTokens[0], prog);
            Assert.Contains("blinking", colorHelp.Summary, StringComparison.OrdinalIgnoreCase);

            var strToken = lineTokens.First(t => t.Kind == QBasicTokenKind.StringLiteral);
            var strHelp = QBasicHelpCatalog.DescribeToken(strToken, prog);
            Assert.Contains("Code Page 437", strHelp.Summary);

            var subToken = lineTokens.Last();
            var subHelp = QBasicHelpCatalog.DescribeToken(subToken, prog);
            Assert.Contains("SUB MAINMENU", subHelp.Term);
        }

        private static async Task<bool> WaitForScreenTextAsync(VirtualScreenBuffer screen, string expected, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (screen.SnapshotPlainText().Contains(expected, StringComparison.OrdinalIgnoreCase))
                    return true;
                await Task.Delay(20);
            }
            return false;
        }
    }
}
