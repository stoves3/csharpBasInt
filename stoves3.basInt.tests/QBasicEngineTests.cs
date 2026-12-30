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
    public class ScriptedTestHost : IQBasicHost, IAudioSink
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
        public PcMemoryMap Memory { get; } = new();
        public VirtualMouseState Mouse { get; } = new();
        public IAudioSink AudioSink => this;
        public List<(byte[] Samples, int Rate)> PlayedPcm { get; } = new();
        public List<MidiSequence> PlayedMidis { get; } = new();
        public int MidiStops { get; private set; }
        public void PlayPcm8(byte[] samples, int sampleRate) => PlayedPcm.Add((samples, sampleRate));
        public void StopPcm() { }
        public void PlayMidi(MidiSequence sequence) => PlayedMidis.Add(sequence);
        public void StopMidi() => MidiStops++;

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

        public Action OnBeforeReadLine { get; set; }

        public Task<string> ReadLineAsync(CancellationToken cancellationToken)
        {
            OnBeforeReadLine?.Invoke();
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

        public System.Collections.Concurrent.ConcurrentQueue<string> Logs = new(); public void LogEvent(string message) { Logs.Enqueue(message); }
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

        [Fact]
        public async Task BasPackageImporter_UnzipsPackageWithAssets_ReportsProgressAndProducesPlayableProgram()
        {
            // Build an in-memory .ZIP containing a subfolder with a .BAS file + a .DAT dependency
            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var basEntry = zip.CreateEntry("DUNGEON/DUNGEON.BAS");
                    using (var sw = new StreamWriter(basEntry.Open()))
                    {
                        sw.Write(@"CLS
OPEN ""DATA\ROOM.DAT"" FOR INPUT AS #1
LINE INPUT #1, TITLE$
CLOSE #1
PRINT ""LOADED: ""; TITLE$
END");
                    }

                    var datEntry = zip.CreateEntry("DUNGEON/DATA/ROOM.DAT");
                    using (var sw = new StreamWriter(datEntry.Open()))
                    {
                        sw.WriteLine("EMERALD CAVERN");
                    }
                }
                zipBytes = ms.ToArray();
            }

            var host = new ScriptedTestHost();
            var reports = new List<ImportProgressReport>();
            var progress = new Progress<ImportProgressReport>(r => { lock (reports) reports.Add(r); });

            var importResult = await BasPackageImporter.ImportAsync(
                new[] { new RawUploadedFile { FileName = "DUNGEON.ZIP", Bytes = zipBytes } },
                host.FileSystem,
                progress);

            // Allow Progress<T> callbacks to flush
            await Task.Delay(30);

            Assert.Empty(importResult.Warnings);
            Assert.Equal(2, importResult.ExtractedZipFilesCount);
            Assert.NotNull(importResult.PrimaryProgram);
            Assert.Equal("DUNGEON.BAS", importResult.PrimaryProgram.FileName);
            Assert.Contains("EMERALD CAVERN", System.Text.Encoding.UTF8.GetString(host.FileSystem.GetAllFiles().First(f => f.FileName == "ROOM.DAT").Content));
            Assert.NotEmpty(importResult.PrimaryProgram.Transpiled.CSharpCode);
            Assert.Contains("LOADED:", importResult.PrimaryProgram.Transpiled.CSharpCode);
            Assert.True(reports.Count >= 3, "Expected multi-stage progress reports during ZIP import.");
            Assert.Equal(100, reports.Last().Percent);

            // Execute the newly imported program directly against the mounted VFS asset!
            var interp = new QBasicInterpreter(importResult.PrimaryProgram.Program, host, importResult.PrimaryProgram.Transpiled.BasToCSharpLineMap);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Contains("LOADED: EMERALD CAVERN", host.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task GraphicsScreenModes_13And12_ReportBitDepthPagesPaletteAndVramTelemetry()
        {
            var host = new ScriptedTestHost();
            host.Config.MonitorProfileId = MonitorProfileId.VgaColor;

            string bas13 = @"SCREEN 13
LINE (10, 10)-(200, 150), 14, B
CIRCLE (160, 100), 40, 11
END";
            var prog13 = QBasicParser.Parse(bas13, "MODE13.BAS");
            var interp13 = new QBasicInterpreter(prog13, host);
            await interp13.RunAsync(CancellationToken.None);

            var snap13 = interp13.CaptureTelemetry();
            Assert.Equal(13, snap13.ScreenMode);
            Assert.True(snap13.IsGraphicsMode);
            Assert.Equal(320, snap13.PixelWidth);
            Assert.Equal(200, snap13.PixelHeight);
            Assert.Equal(8, snap13.BitDepthBpp);
            Assert.Equal(256, snap13.SimultaneousColors);
            Assert.Equal(262144, snap13.PaletteColors);
            Assert.Equal(1, snap13.TotalVideoPages);
            Assert.Equal(64000, snap13.BytesPerVideoPage);
            Assert.Equal("A000:0000", snap13.VideoSegmentAddress);
            Assert.Equal(2, snap13.GraphicsPrimitivesCount);

            string bas12 = @"SCREEN 12
CIRCLE (320, 240), 90, 10
END";
            var prog12 = QBasicParser.Parse(bas12, "MODE12.BAS");
            var interp12 = new QBasicInterpreter(prog12, host);
            await interp12.RunAsync(CancellationToken.None);

            var snap12 = interp12.CaptureTelemetry();
            Assert.Equal(12, snap12.ScreenMode);
            Assert.True(snap12.IsGraphicsMode);
            Assert.Equal(640, snap12.PixelWidth);
            Assert.Equal(480, snap12.PixelHeight);
            Assert.Equal(4, snap12.BitDepthBpp);
            Assert.Equal(16, snap12.SimultaneousColors);
            Assert.Equal(1, snap12.TotalVideoPages);
            Assert.Equal(153600, snap12.BytesPerVideoPage);
            Assert.Equal(80, snap12.TextColumns);
            Assert.Equal(30, snap12.TextRows);
            Assert.Equal("A000:0000", snap12.VideoSegmentAddress);
            Assert.Equal(1, snap12.GraphicsPrimitivesCount);
        }

        [Fact]
        public async Task SwarmBas_ParsesTranspilesAndAnimatesBeesInScreen13()
        {
            string swarmPath = "/home/antigravity/upload/2ee4f4e6-97e0-4e39-8b82-d9b31e215279/SWARM.BAS";
            if (!File.Exists(swarmPath)) return;

            string source = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(swarmPath));
            var prog = QBasicParser.Parse(source, "SWARM.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);

            Assert.Contains("BEE", prog.UserTypes.Keys);
            Assert.Contains("MOVEBEE", prog.Procedures.Keys);
            Assert.Contains("MOVEQUEEN", prog.Procedures.Keys);
            Assert.Contains("public class BEE", transpiled.CSharpCode);

            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host, transpiled.BasToCSharpLineMap);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var runTask = interp.RunAsync(cts.Token);

            // Let bees animate for a bit, then send spacebar to exit cleanly
            await Task.Delay(250);
            host.EnqueueKeys(" ");
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Equal(13, host.Screen.ScreenModeNumber);
            Assert.True(host.Screen.GraphicsOperationsCount > 50, "Expected SWARM.BAS to plot pixels for bees and queen.");
        }

        [Fact]
        public async Task BsaveBloadGetPut_PixelRoundTrip_MatchesExactSpritePixels()
        {
            var host = new ScriptedTestHost();
            string bas = @"SCREEN 13
CLS
LINE (10, 10)-(25, 25), 14, BF
PSET (15, 15), 12
DIM SHARED PIC(1 TO 65)
GET (10, 10)-(25, 25), PIC
DEF SEG = VARSEG(PIC(1))
BSAVE ""TILE1.SQR"", VARPTR(PIC(1)), 65 * 4
DEF SEG
CLS
DIM SHARED LOADED(1 TO 65)
DEF SEG = VARSEG(LOADED(1))
BLOAD ""TILE1.SQR"", VARPTR(LOADED(1))
DEF SEG
PUT (100, 50), LOADED, PSET
C1 = POINT(100, 50)
C2 = POINT(105, 55)
PRINT C1; C2
END";
            var prog = QBasicParser.Parse(bas, "BSAVETEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.True(host.FileSystem.TryGetFile("TILE1.SQR", out var savedFile));
            Assert.Equal(0xFD, savedFile.Content[0]); // Authentic DOS BSAVE magic byte
            Assert.Equal(7 + 260, savedFile.Content.Length);
            Assert.Equal(14, host.Screen.GetPixelColor(100, 50));
            Assert.Equal(12, host.Screen.GetPixelColor(105, 55));
        }

        [Fact]
        public async Task VirtualDosShell_And_OnErrorResume_WorkLikeQBasic()
        {
            var host = new ScriptedTestHost();
            host.FileSystem.WriteFile("C:\\QBASIC\\GRASS.SQR", new byte[] { 0xFD, 0, 0, 0, 0, 4, 0, 8, 0, 1, 0 }, "Image");
            host.FileSystem.WriteFile("C:\\QBASIC\\WATER.SQR", new byte[] { 0xFD, 0, 0, 0, 0, 4, 0, 8, 0, 1, 0 }, "Image");

            string bas = @"ON ERROR GOTO errtrap
OPEN ""MISSING.TMP"" FOR INPUT AS #1
PRINT ""AFTER_ERR=""; ERRVAL
SHELL ""dir/b *.sqr > flist.tmp""
OPEN ""flist.tmp"" FOR INPUT AS #2
DO WHILE NOT EOF(2)
  LINE INPUT #2, F$
  IF F$ <> """" THEN PRINT ""FOUND:""; F$
LOOP
CLOSE #2
SHELL ""ERASE flist.tmp""
END
errtrap:
ERRVAL = ERR
RESUME NEXT";

            var prog = QBasicParser.Parse(bas, "SHELLTEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            string screen = host.Screen.SnapshotPlainText();
            Assert.Contains("AFTER_ERR= 53", screen);
            Assert.Contains("FOUND:GRASS.SQR", screen);
            Assert.Contains("FOUND:WATER.SQR", screen);
            Assert.False(host.FileSystem.TryGetFile("flist.tmp", out _));
        }

        [Fact]
        public async Task RpgGenSuite_LauncherChainsToGameInfoViaRun()
        {
            string uploadDir = "/home/antigravity/upload/2ee4f4e6-97e0-4e39-8b82-d9b31e215279";
            if (!Directory.Exists(uploadDir)) return;

            var host = new ScriptedTestHost();
            string launcherSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "LAUNCHER.BAS")));
            string gameInfoSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "GAMEINFO.BAS")));
            host.FileSystem.WriteTextFile("C:\\QBASIC\\LAUNCHER.BAS", launcherSrc, "Program");
            host.FileSystem.WriteTextFile("C:\\QBASIC\\GAMEINFO.BAS", gameInfoSrc, "Program");

            var prog = QBasicParser.Parse(launcherSrc, "LAUNCHER.BAS");
            var interp = new QBasicInterpreter(prog, host);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var runTask = interp.RunAsync(cts.Token);

            Assert.True(await WaitForScreenTextAsync(host.Screen, "RPG Generator", TimeSpan.FromSeconds(3)));
            // Press G -> chains to GAMEINFO.BAS -> fades "Game Info v1.0" -> chains back to LAUNCHER.BAS!
            host.EnqueueKeys("G");
            Assert.True(await WaitForScreenTextAsync(host.Screen, "Game Info v1.0", TimeSpan.FromSeconds(5)));

            // Wait until it returns to RPG Generator menu, then press X to exit cleanly
            Assert.True(await WaitForScreenTextAsync(host.Screen, "E(x)it", TimeSpan.FromSeconds(5)));
            host.EnqueueKeys("X");
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
        }

        [Fact]
        public async Task All13UploadedBasPrograms_ParseAndTranspileQuicklyWithoutHanging()
        {
            string uploadDir = "/home/antigravity/upload/2ee4f4e6-97e0-4e39-8b82-d9b31e215279";
            if (!Directory.Exists(uploadDir)) return;

            var files = Directory.GetFiles(uploadDir, "*.BAS").OrderBy(f => f).ToList();
            Assert.Equal(13, files.Count);

            var sw = Stopwatch.StartNew();
            foreach (var file in files)
            {
                string name = Path.GetFileName(file);
                string src = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(file));
                var prog = QBasicParser.Parse(src, name);
                var cs = QBasicToCSharpTranspiler.Transpile(prog);

                Assert.True(prog.MainStatements.Count > 0, $"{name} produced no main statements.");
                Assert.False(string.IsNullOrWhiteSpace(cs.CSharpCode), $"{name} produced empty C# code.");
            }
            sw.Stop();
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"All 13 BAS programs should parse & transpile rapidly (took {sw.Elapsed}).");
        }

        [Fact]
        public async Task InkeyAndChr_EnterEscapeArrowsAndBackspace_MatchQBasicCodes()
        {
            var host = new ScriptedTestHost();
            string bas = @"DIM log$(1 TO 5)
count = 0
DO
  k$ = INKEY$
  IF k$ <> """" THEN
    count = count + 1
    SELECT CASE k$
      CASE CHR$(13): log$(count) = ""ENTER""
      CASE CHR$(27): log$(count) = ""ESC""
      CASE CHR$(8):  log$(count) = ""BS""
      CASE CHR$(0) + ""H"": log$(count) = ""UP""
      CASE CHR$(0) + ""P"": log$(count) = ""DOWN""
      CASE ELSE: log$(count) = ""OTHER:"" + STR$(ASC(k$))
    END SELECT
  END IF
LOOP UNTIL count = 5
FOR i = 1 TO 5
  PRINT log$(i)
NEXT
END";
            var prog = QBasicParser.Parse(bas, "INKEYTEST.BAS");
            var interp = new QBasicInterpreter(prog, host);

            host.EnqueueKeys("\r", "\x1B", "\b", "\0H", "\0P");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await interp.RunAsync(cts.Token);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            string screen = host.Screen.SnapshotPlainText();
            Assert.Contains("ENTER", screen);
            Assert.Contains("ESC", screen);
            Assert.Contains("BS", screen);
            Assert.Contains("UP", screen);
            Assert.Contains("DOWN", screen);
        }

        [Fact]
        public async Task Screen13TextRasterization_CursorVisibility_And_CanonicalSuffixVars_WorkAccurately()
        {
            var host = new ScriptedTestHost();
            string bas = @"DECLARE SUB center (l!, c$)
SCREEN 13
CLS
c0 = 0
LOCATE 1, 1
PRINT ""TOP""
center 10, ""CENTERED""
LOCATE ,, 1
END

SUB center (l!, c$)
  LOCATE l, 20 - INT(LEN(c$) / 2)
  PRINT c$
END SUB";
            var prog = QBasicParser.Parse(bas, "GFXTEXT.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Equal(13, host.Screen.ScreenModeNumber);
            Assert.Equal(40, host.Screen.Columns);
            Assert.Equal(25, host.Screen.Rows);
            Assert.True(host.Screen.CursorVisible, "LOCATE ,,1 must set CursorVisible = true.");

            // Row 1 ("TOP") must be on row 0 (pixels y = 0..7)
            var cells = host.Screen.SnapshotCells();
            Assert.Equal('T', cells[0, 0].Character);
            Assert.Equal('O', cells[0, 1].Character);
            Assert.Equal('P', cells[0, 2].Character);

            bool topHasLitPixels = false;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 24; x++)
                    if (host.Screen.GetPixelColor(x, y) != 0) topHasLitPixels = true;
            Assert.True(topHasLitPixels, "SCREEN 13 text on row 1 must rasterize directly into top 8px scanlines.");

            // SUB center (l!, c$) with LOCATE l must place "CENTERED" on row 10 (index 9), NOT row 2!
            string row10 = new string(Enumerable.Range(0, 40).Select(c => cells[9, c].Character).ToArray());
            Assert.Contains("CENTERED", row10);

            // LOCATE ,,0 hides cursor again
            host.Screen.Locate(null, null, false);
            Assert.False(host.Screen.CursorVisible);

            // Verify 40-col pending wrap does not skip a line on exact 40-char PRINT
            host.Screen.Cls();
            host.Screen.Locate(1, 1);
            host.Screen.WriteText(new string('A', 40), appendNewLine: true);
            Assert.Equal(2, host.Screen.CursorRow);
            Assert.Equal(1, host.Screen.CursorCol);

            // Verify LINE ..., BF overwrites rasterized text pixels (like CLSBOX in PXPNTPLS.BAS)
            host.Screen.DrawLine(0, 0, 319, 7, 0, isBox: true, filled: true);
            bool anyLitAfterErase = false;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 320; x++)
                    if (host.Screen.GetPixelColor(x, y) != 0) anyLitAfterErase = true;
            Assert.False(anyLitAfterErase, "LINE (0,0)-(319,7), 0, BF should overwrite printed text pixels cleanly.");
        }

        [Fact]
        public void CpuPresets_MatchUpdatedPentiumIIAndPentiumIIILineup()
        {
            Assert.Equal(11, SystemConfig.CpuPresets.Count);

            var expected = new[]
            {
                (CpuProfileId.IbmPcXt8088, 4.77, "IBM PC/XT — 8088 @ 4.77 MHz"),
                (CpuProfileId.IbmPcAt80286, 12.0, "IBM PC/AT — 80286 @ 12 MHz"),
                (CpuProfileId.Intel386Dx33, 33.0, "386DX @ 33 MHz (QBasic 1.1 Era)"),
                (CpuProfileId.Intel486Dx266, 66.0, "486DX2 @ 66 MHz"),
                (CpuProfileId.Pentium133, 133.0, "Pentium @ 133 MHz"),
                (CpuProfileId.PentiumII233, 233.0, "Pentium II @ 233 MHz"),
                (CpuProfileId.PentiumII450, 450.0, "Pentium II @ 450 MHz"),
                (CpuProfileId.PentiumIII733, 733.0, "Pentium III @ 733 MHz (133 MHz FSB)"),
                (CpuProfileId.PentiumIII1000, 1000.0, "Pentium III @ 1 GHz (133 MHz FSB)"),
                (CpuProfileId.PentiumIII1400, 1400.0, "Pentium III @ 1.4 GHz (133 MHz FSB)")
            };

            int prevSpeed = 0;
            foreach (var (id, mhz, name) in expected)
            {
                Assert.True(SystemConfig.CpuPresets.ContainsKey(id), $"Missing CPU preset {id}");
                var preset = SystemConfig.CpuPresets[id];
                Assert.Equal(name, preset.Name);
                Assert.Equal(mhz, preset.ClockMhz);
                Assert.True(preset.StatementsPerSecond > prevSpeed, $"{id} speed should exceed previous tier.");
                prevSpeed = preset.StatementsPerSecond;
            }

            Assert.True(SystemConfig.CpuPresets.ContainsKey(CpuProfileId.ModernTurbo));
            Assert.Equal("Turbo / Unlimited (Host .NET)", SystemConfig.CpuPresets[CpuProfileId.ModernTurbo].Name);
            Assert.Equal(0, SystemConfig.CpuPresets[CpuProfileId.ModernTurbo].StatementsPerSecond);
        }

        [Fact]
        public async Task RunRpgBas_PrintsPromptAtTopRow1_And_RespondsToEscapeKey()
        {
            string uploadDir = "/home/antigravity/upload/2ee4f4e6-97e0-4e39-8b82-d9b31e215279";
            if (!Directory.Exists(uploadDir)) return;

            var host = new ScriptedTestHost();
            string runRpgSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "RUNRPG.BAS")));
            string launcherSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "LAUNCHER.BAS")));
            host.FileSystem.WriteTextFile("C:\\QBASIC\\RUNRPG.BAS", runRpgSrc, "Program");
            host.FileSystem.WriteTextFile("C:\\QBASIC\\LAUNCHER.BAS", launcherSrc, "Program");
            host.FileSystem.WriteTextFile("C:\\QBASIC\\chars\\DEFAULT.man",
                "1,\"HERO\",100,100,50,50\r\n" +
                "\"MANR.SQR\",\"MANL.SQR\",\"MANU.SQR\",\"MAND.SQR\"\r\n" +
                "\"MANR.SQR\",\"MANR.SQR\",\"MANR.SQR\",\"MANR.SQR\"\r\n" +
                "1,0,10,10\r\n" +
                "5,5,1\r\n" +
                "\"GRASS\"\r\n", "Data");
            host.FileSystem.WriteTextFile("C:\\QBASIC\\worlds\\DEFAULT.wld",
                "\"OVERWLD\",2,2,1,1\r\n" +
                "\"\"\r\n\"\"\r\n\"\"\r\n\"\"\r\n", "Data");

            string capturedRow1AtPrompt = null;
            bool capturedCursorVisibleAtPrompt = true;
            host.OnBeforeReadLine = () =>
            {
                var cells = host.Screen.SnapshotCells();
                capturedRow1AtPrompt = new string(Enumerable.Range(0, 40).Select(c => cells[0, c].Character).ToArray());
                capturedCursorVisibleAtPrompt = host.Screen.CursorVisible;
            };
            host.EnqueueLine("");

            var prog = QBasicParser.Parse(runRpgSrc, "RUNRPG.BAS");
            var interp = new QBasicInterpreter(prog, host);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var runTask = interp.RunAsync(cts.Token);

            // 1) Wait until HUD draws TIME: at Row 10 Col 29 & DAY at Row 12 Col 33
            bool reachedTime = await WaitForScreenTextAsync(host.Screen, "TIME:", TimeSpan.FromSeconds(4));
            Assert.True(reachedTime, $"RUNRPG.BAS did not draw TIME:. Status={interp.Status}, Error={interp.ErrorMessage}");

            // Verify initial prompt WAS on Row 1 (top of SCREEN 13), NOT middle of screen!
            Assert.NotNull(capturedRow1AtPrompt);
            Assert.Contains("Game Name (Enter for default):", capturedRow1AtPrompt);
            Assert.False(capturedCursorVisibleAtPrompt, "CursorVisible defaults to false in SCREEN 13.");

            var hudCells = host.Screen.SnapshotCells();
            string row10 = new string(Enumerable.Range(0, 40).Select(c => hudCells[9, c].Character).ToArray());
            string row12 = new string(Enumerable.Range(0, 40).Select(c => hudCells[11, c].Character).ToArray());
            Assert.Equal("TIME:", row10.Substring(28, 5));
            Assert.Equal("DAY", row12.Substring(32, 3));

            // 2) Press Escape (CHR$(27)) -> RUNRPG chains back to LAUNCHER.BAS -> press X to exit
            host.EnqueueKeys("\x1B");
            { await Task.Delay(1500); string dbg = $"pending={host.HasPendingKey()} logs={string.Join("; ", host.Logs)}"; bool okL = await WaitForScreenTextAsync(host.Screen, "RPG Generator", TimeSpan.FromSeconds(4)); Assert.True(okL, $"St={interp.Status} Err={interp.ErrorMessage} Line={interp.CurrentBasLine} {dbg}\n{host.Screen.SnapshotPlainText()}"); }
            host.EnqueueKeys("X");
            await runTask;

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
        }

        [Fact]
        public async Task SubAndFunctionRecognition_CaseInsensitive_AboveOrBelow_WithoutDeclare_Works()
        {
            var host = new ScriptedTestHost();
            string bas = @"DEFINT A-Z
DEF Fnr (X) = X * 2 + 1

SUB AboveSub
  PRINT ""ABOVE:"" + STR$(Fnr(4))
END SUB

aboveSub
belowSub 7
BelowSub(9)
PRINT ""BONUS:"" + STR$(calcBonus(5))
END

SUB BelowSub (n)
  PRINT ""BELOW:"" + STR$(n)
END SUB

FUNCTION CalcBonus% (v)
  CalcBonus% = v * 10
END FUNCTION";

            var prog = QBasicParser.Parse(bas, "SUBTEST.BAS");
            Assert.True(prog.Procedures.ContainsKey("ABOVESUB"));
            Assert.True(prog.Procedures.ContainsKey("BELOWSUB"));
            Assert.True(prog.Procedures.ContainsKey("FNR"));
            Assert.True(prog.Procedures.ContainsKey("CALCBONUS%"));

            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string screen = host.Screen.SnapshotPlainText();
            Assert.Contains("ABOVE: 9", screen);
            Assert.Contains("BELOW: 7", screen);
            Assert.Contains("BELOW: 9", screen);
            Assert.Contains("BONUS: 50", screen);
        }

        [Fact]
        public async Task PcopyAndMultiPageVideoRam_SimulatesActiveVisualPagesAndCopiesCleanly()
        {
            var host = new ScriptedTestHost();
            string bas = @"SCREEN 7, 0, 1, 0
LINE (4, 4)-(12, 12), 12, BF
SCREEN 7, 0, 2, 0
PCOPY 1, 2
PSET (20, 20), 14
PCOPY 2, 0
END";

            var prog = QBasicParser.Parse(bas, "PCOPYTEST.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);
            Assert.Contains("PCOPY(1, 2);", transpiled.CSharpCode);
            Assert.Contains("PCOPY(2, 0);", transpiled.CSharpCode);
            Assert.Contains("SCREEN(7, 0, 1, 0);", transpiled.CSharpCode);

            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Equal(7, host.Screen.ScreenModeNumber);
            Assert.Equal(8, host.Screen.TotalPages);
            Assert.Equal(2, host.Screen.ActivePage);
            Assert.Equal(0, host.Screen.VisualPage);
            Assert.Equal(12, host.Screen.GetVisualPixelColor(8, 8));
            Assert.Equal(14, host.Screen.GetVisualPixelColor(20, 20));
            Assert.Equal(2, host.Screen.PageCopyCount);
            Assert.True(host.Screen.PageSwitchCount >= 1);

            var telemetry = interp.CaptureTelemetry();
            Assert.Equal(2, telemetry.PageCopyCount);
            Assert.Contains("PCOPY 2", telemetry.LastPcopySummary);
            Assert.Contains(0, telemetry.PopulatedVideoPages);
            Assert.Contains(1, telemetry.PopulatedVideoPages);
            Assert.Contains(2, telemetry.PopulatedVideoPages);
        }

        [Fact]
        public async Task BalloonXBas_ParsesTranspilesLoadsAllSpritesAndRendersIntroAndTitleScreen()
        {
            string basPath = "/home/antigravity/upload/a49f70e3-3a13-4b6a-8881-13cfca3d47a9/BALLOONX.BAS";
            if (!File.Exists(basPath)) return;

            string src = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(basPath));
            var prog = QBasicParser.Parse(src, "BALLOONX.BAS");
            var transpiled = QBasicToCSharpTranspiler.Transpile(prog);

            Assert.Equal(1, prog.OptionBase);
            Assert.True(prog.Procedures.Count >= 34, $"Expected >= 34 SUB/FUNCTION/DEF FN procedures, got {prog.Procedures.Count}");
            Assert.True(prog.DataItems.Count > 4000, $"Expected > 4000 DATA items, got {prog.DataItems.Count}");

            // C# output must emit live _dataTable, READ_NUM/READ_STR, and PCOPY (not commented out)
            Assert.Contains("private static readonly object[] _dataTable", transpiled.CSharpCode);
            Assert.Contains("READ_NUM()", transpiled.CSharpCode);
            Assert.Contains("READ_STR()", transpiled.CSharpCode);
            Assert.Contains("PCOPY(1, 0);", transpiled.CSharpCode);
            Assert.Contains("PCOPY(2, 0);", transpiled.CSharpCode);

            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var runTask = interp.RunAsync(cts.Token);

            // Wait until BALLOONX finishes loading sprites, builds pages 0/1/3/4/5/6, and pauses at DoIntro A$ = INPUT$(1)
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);
            while (DateTime.UtcNow < deadline && interp.Status != ExecutionStatus.WaitingForInput && interp.Status != ExecutionStatus.Error)
            {
                await Task.Delay(25);
            }

            Assert.NotEqual(ExecutionStatus.Error, interp.Status);
            Assert.Equal(ExecutionStatus.WaitingForInput, interp.Status);
            Assert.Equal(7, host.Screen.ScreenModeNumber);
            Assert.True(host.Screen.PageCopyCount >= 1, "PCOPY 1, 0 should have copied intro screen to VisualPage 0.");

            // Verify Manny sprite (54x27 at x=133, y=87) rendered non-zero pixels on VisualPage 0!
            int mannyLit = 0;
            for (int y = 87; y < 87 + 27; y++)
                for (int x = 133; x < 133 + 54; x++)
                    if (host.Screen.GetVisualPixelColor(x, y) != 0) mannyLit++;
            Assert.True(mannyLit > 100, $"Expected Manny sprite from DATA to render > 100 lit pixels on Page 0, got {mannyLit}.");

            // Verify off-screen Page 4 (Help) and Page 6 (Author Info) were populated with sprites & text
            Assert.Contains("CONTROLS", host.Screen.SnapshotPlainText(page: 4));
            Assert.Contains("Manny Najera", host.Screen.SnapshotPlainText(page: 6));
            Assert.True(host.Screen.CountNonZeroPixels(page: 6) > 2000, "Author Info portrait sprite me(2002) should render on Page 6.");

            // Press a key to pass DoIntro INPUT$(1) -> plays star explosion & curtain wipe -> MakeTitleScreen -> DoMenu!
            host.EnqueueKeys(" ");
            bool reachedTitle = await WaitForScreenTextAsync(host.Screen, "Start Game", TimeSpan.FromSeconds(6));
            Assert.True(reachedTitle, $"Expected Title Screen ('Start Game') after pressing key in DoIntro. Status={interp.Status}, Error={interp.ErrorMessage}");

            // Verify Title sprite (99x21 at x=108, y=47) rendered lit pixels on VisualPage 0!
            int titleLit = 0;
            for (int y = 47; y < 47 + 21; y++)
                for (int x = 108; x < 108 + 99; x++)
                    if (host.Screen.GetVisualPixelColor(x, y) != 0) titleLit++;
            Assert.True(titleLit > 200, $"Expected Title sprite from DATA to render > 200 lit pixels on Page 0, got {titleLit}.");
            Assert.True(host.Screen.PageCopyCount > 20, $"Expected many PCOPY swaps during intro/title wipe, got {host.Screen.PageCopyCount}.");

            cts.Cancel();
            await runTask;
        }

        [Fact]
        public async Task WetSpotBas_ParsesWithoutUndefinedSubError_AndHandlesIndexedGetPutAndMultiNext()
        {
            // Verify synthetic reproduction of WETSPOT.BAS line 715 pattern:
            // GET (ii * 16, i * 16)-((ii * 16) + 15, (i * 16) + 15), Crab&((2000 * i) + (100 * ii))
            // plus multi-variable NEXT ii, i and comma-separated CONST declarations.
            string synthBas = @"DEFINT A-Z
CONST FALSE = 0, TRUE = NOT FALSE
CONST MAXENEMIES = 16, BONUS = 500
SCREEN 13
DIM Crab&(8000)
LINE (16, 16)-(31, 31), 12, BF
FOR i = 0 TO 1
  FOR ii = 0 TO 1
    GET (ii * 16, i * 16)-((ii * 16) + 15, (i * 16) + 15), Crab&((2000 * i) + (100 * ii))
  NEXT ii, i
CLS
PUT (60, 60), Crab&(2100), PSET
TIMER OFF
PALETTE
PRINT ""OK""; TRUE; BONUS
END";
            var synthHost = new ScriptedTestHost();
            var synthProg = QBasicParser.Parse(synthBas, "WETSPOT_SYNTH.BAS");
            var synthInterp = new QBasicInterpreter(synthProg, synthHost);
            await synthInterp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, synthInterp.Status);
            Assert.Null(synthInterp.ErrorMessage);
            Assert.Equal(12, synthHost.Screen.GetVisualPixelColor(65, 65));
            Assert.Contains("OK-1  500", synthHost.Screen.SnapshotPlainText());

            // Also parse the full attached WETSPOT.BAS if present in workspace upload directory
            string wetSpotPath = "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/WETSPOT.BAS";
            if (!File.Exists(wetSpotPath)) return;

            string wetSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(wetSpotPath));
            var wetProg = QBasicParser.Parse(wetSrc, "WETSPOT.BAS");

            // Ensure line 715 parsed as GetGraphicsStmt with IndexExpr and NOT a bogus CallStmt("II")
            var allCalls = new List<CallStmt>();
            void CollectCalls(IEnumerable<BasStatement> stmts)
            {
                foreach (var s in stmts)
                {
                    if (s is CallStmt cs) allCalls.Add(cs);
                    else if (s is IfStmt ifs) { foreach (var br in ifs.Branches) CollectCalls(br.Statements); }
                    else if (s is ForStmt fs) CollectCalls(fs.Body);
                    else if (s is DoLoopStmt dl) CollectCalls(dl.Body);
                    else if (s is WhileStmt ws) CollectCalls(ws.Body);
                    else if (s is SelectCaseStmt sc) { foreach (var c in sc.Cases) CollectCalls(c.Statements); }
                }
            }
            CollectCalls(wetProg.MainStatements);
            foreach (var proc in wetProg.Procedures.Values) CollectCalls(proc.Body);
            Assert.DoesNotContain(allCalls, c => c.ProcedureName.Equals("II", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(allCalls, c => c.ProcedureName.Equals("I", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task DirectMemoryPrograms_Peeking_DefSegCapsLock_T2_Animate_3DExp2_ExecuteAuthentically()
        {
            const string uploadDir = "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989";

            // 1. PEEKING.BAS: SCREEN 13 -> DEF SEG = &H40 -> PEEK(&H49) == 19, PEEK(&H75) == hard drives count
            string peekingSrc = File.Exists(Path.Combine(uploadDir, "PEEKING.BAS"))
                ? Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "PEEKING.BAS")))
                : "SCREEN 13\nDEF SEG = &H40\nPRINT PEEK(&H49)\nPRINT PEEK(&H75)\nDEF SEG\n";
            {
                var host = new ScriptedTestHost();
                var prog = QBasicParser.Parse(peekingSrc, "PEEKING.BAS");
                var interp = new QBasicInterpreter(prog, host);
                await interp.RunAsync(CancellationToken.None);

                Assert.Equal(ExecutionStatus.Completed, interp.Status);
                Assert.Null(interp.ErrorMessage);
                string text = host.Screen.SnapshotPlainText();
                Assert.Contains("19", text); // 0x13 = 19 (VGA Mode 13h)
                Assert.Contains("1", text);  // 1 mounted hard drive (C:)
            }

            // 2. DEFSG_EX.BAS: DEF SEG = 0 -> POKE &H0417 sets Caps Lock (0x40), LINE INPUT uppercases, CapsOff clears bit
            string defSegSrc = File.Exists(Path.Combine(uploadDir, "DEFSG_EX.BAS"))
                ? Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(Path.Combine(uploadDir, "DEFSG_EX.BAS")))
                : "CapsOn\nLINE INPUT \"Prompt: \", S$\nCapsOff\nEND\nSUB CapsOn\nDEF SEG = 0\nPOKE &H0417, PEEK(&H0417) OR &H40\nDEF SEG\nEND SUB\nSUB CapsOff\nDEF SEG = 0\nPOKE &H0417, PEEK(&H0417) AND &HBF\nDEF SEG\nEND SUB";
            {
                var host = new ScriptedTestHost();
                bool capsWasOnDuringInput = false;
                host.OnBeforeReadLine = () => { capsWasOnDuringInput = host.Memory.IsCapsLockOn; };
                host.EnqueueLine("hello qbasic");
                host.EnqueueKeys(" ");

                var prog = QBasicParser.Parse(defSegSrc, "DEFSG_EX.BAS");
                var interp = new QBasicInterpreter(prog, host);
                await interp.RunAsync(CancellationToken.None);

                Assert.Equal(ExecutionStatus.Completed, interp.Status);
                Assert.Null(interp.ErrorMessage);
                Assert.True(capsWasOnDuringInput, "CapsOn should have set BIOS 0040:0017 bit 6 before LINE INPUT.");
                Assert.False(host.Memory.IsCapsLockOn, "CapsOff should have cleared BIOS 0040:0017 bit 6.");
                var telemetry = interp.CaptureTelemetry();
                var sVar = telemetry.Variables.FirstOrDefault(v => v.Name.Equals("S$", StringComparison.OrdinalIgnoreCase));
                Assert.NotNull(sVar);
                Assert.Contains("HELLO QBASIC", sVar.ValueDisplay);
            }

            // 3. T2.BAS: Walks VGA Save Pointer Table far pointers starting at 0040:00A8 and prints with HEX$
            string t2Path = Path.Combine(uploadDir, "T2.BAS");
            if (File.Exists(t2Path))
            {
                var host = new ScriptedTestHost();
                var prog = QBasicParser.Parse(Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(t2Path)), "T2.BAS");
                var interp = new QBasicInterpreter(prog, host);
                await interp.RunAsync(CancellationToken.None);

                Assert.Equal(ExecutionStatus.Completed, interp.Status);
                Assert.Null(interp.ErrorMessage);
                string text = host.Screen.SnapshotPlainText();
                Assert.Contains("C000:100", text);
                Assert.Contains("C000:400", text);
                Assert.Contains("C000:440", text);
            }

            // 4. ANIMATE.BAS: REDIM + ON ERROR GOTO bigger + GET + VARSEG/VARPTR + PEEK/POKE + PUT
            string animatePath = Path.Combine(uploadDir, "ANIMATE.BAS");
            if (File.Exists(animatePath))
            {
                var host = new ScriptedTestHost();
                // Move right ('d'), down ('s'), then press ESC (CHR$(27)) to exit cleanly
                host.EnqueueKeys("d", "s", "\x1b");
                var prog = QBasicParser.Parse(Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(animatePath)), "ANIMATE.BAS");
                var interp = new QBasicInterpreter(prog, host);
                await interp.RunAsync(CancellationToken.None);

                Assert.Equal(ExecutionStatus.Completed, interp.Status);
                Assert.Null(interp.ErrorMessage);
                Assert.Equal(13, host.Screen.ScreenModeNumber);
                Assert.True(host.Screen.CountNonZeroPixels() > 500, "ANIMATE.BAS should draw background and merged sprite pixels in SCREEN 13.");
            }

            // 5. 3DEXP2.BAS: DATA + PEEK(&H6C) BIOS timer ticks + OUT &H3C8/&H3C9 VGA DAC palette + 3D wireframe
            string expPath = Path.Combine(uploadDir, "3DEXP2.BAS");
            if (File.Exists(expPath))
            {
                var host = new ScriptedTestHost();
                // Press space to pass "Press any key to begin...", let it render frames, then press 'q' to quit
                var prog = QBasicParser.Parse(Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(expPath)), "3DEXP2.BAS");
                var interp = new QBasicInterpreter(prog, host);

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var runTask = Task.Run(() => interp.RunAsync(cts.Token));

                bool ready = await WaitForScreenTextAsync(host.Screen, "Press any key to begin", TimeSpan.FromSeconds(5));
                Assert.True(ready);
                host.EnqueueKeys(" ");

                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(4);
                while (DateTime.UtcNow < deadline && (host.Screen.ScreenModeNumber != 13 || host.Screen.CountNonZeroPixels() < 40))
                {
                    await Task.Delay(25);
                }

                Assert.NotEqual(ExecutionStatus.Error, interp.Status);
                Assert.Equal(13, host.Screen.ScreenModeNumber);
                Assert.True(host.Screen.CountNonZeroPixels() >= 40, "3DEXP2.BAS should render 3D wireframe lines in SCREEN 13.");

                // Verify VGA DAC palette was programmed via OUT &H3C8/&H3C9 (color 63 -> pure red #FF0000)
                var (r, g, b) = host.Screen.GetPaletteColor(63);
                Assert.True(r >= 240 && g == 0 && b == 0, $"Expected OUT &H3C9 red ramp for color 63, got RGB({r},{g},{b}).");

                host.EnqueueKeys("q");
                await Task.WhenAny(runTask, Task.Delay(2000));
                cts.Cancel();
                await runTask;
            }
        }

        [Fact]
        public void MemoryAddressHelpLookup_ExplainsBiosAndDosAddressesWithLiveRuntimeValues()
        {
            var host = new ScriptedTestHost();
            host.Screen.SetScreenMode(13);

            string bas = @"SCREEN 13
DEF SEG = &H40
PRINT PEEK(&H49)
PRINT PEEK(&H75)
PRINT PEEK(&H6C)
DEF SEG = 0
POKE &H0417, PEEK(&H0417) OR &H40
OUT &H3C8, 1";
            var prog = QBasicParser.Parse(bas, "MEMHELP.BAS");

            // Token &H49 on line 3 (under DEF SEG = &H40) -> BIOS Video Mode (0040:0049) == 0x13 (19)
            var tok49 = QBasicLexer.TokenizeLine(prog.SourceLines[2], 3).First(t => t.Text == "&H49");
            var help49 = QBasicHelpCatalog.DescribeToken(tok49, prog, telemetry: null, memory: host.Memory, host: host);
            Assert.NotNull(help49);
            Assert.Contains("0040:0049", help49.Term);
            Assert.Contains("video mode", help49.Summary, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("0x13", help49.RuntimeHint);

            // Token &H75 on line 4 (under DEF SEG = &H40) -> Hard Drives count
            var tok75 = QBasicLexer.TokenizeLine(prog.SourceLines[3], 4).First(t => t.Text == "&H75");
            var help75 = QBasicHelpCatalog.DescribeToken(tok75, prog, telemetry: null, memory: host.Memory, host: host);
            Assert.NotNull(help75);
            Assert.Contains("0040:0075", help75.Term);
            Assert.Contains("hard", help75.Summary, StringComparison.OrdinalIgnoreCase);

            // Token &H0417 on line 7 (under DEF SEG = 0) -> Keyboard Shift Flags (0040:0017 / 0000:0417)
            var tok417 = QBasicLexer.TokenizeLine(prog.SourceLines[6], 7).First(t => t.Text == "&H0417");
            var help417 = QBasicHelpCatalog.DescribeToken(tok417, prog, telemetry: null, memory: host.Memory, host: host);
            Assert.NotNull(help417);
            Assert.Contains("0040:0017", help417.Term);
            Assert.Contains("caps lock", help417.Summary, StringComparison.OrdinalIgnoreCase);

            // Token &H3C8 on line 8 (OUT port) -> VGA DAC Write Index
            var tok3c8 = QBasicLexer.TokenizeLine(prog.SourceLines[7], 8).First(t => t.Text == "&H3C8");
            var help3c8 = QBasicHelpCatalog.DescribeToken(tok3c8, prog, telemetry: null, memory: host.Memory, host: host);
            Assert.NotNull(help3c8);
            Assert.Contains("VGA", help3c8.Summary, StringComparison.OrdinalIgnoreCase);

            // Dictionary snapshots cover >= 15 well-known addresses
            var snaps = host.Memory.CaptureKnownAddressSnapshots(host);
            Assert.True(snaps.Count >= 15);
            Assert.Contains(snaps, s => s.Entry.SegmentOffset == "0040:006C");
        }

        [Fact]
        public async Task QbBiRoutines_Interrupt_InterruptX_Int86Old_Int86XOld_Absolute_And_Mouse_WorkAuthentically()
        {
            var host = new ScriptedTestHost();
            host.Mouse.SetVirtualPosition(240, 88);
            host.Mouse.SetButton(0, true); // LMB pressed

            string bas = @"DEFINT A-Z
'$INCLUDE: 'C:\UTILS\QB45\BAS\QB.BI'
DIM inR AS RegType, outR AS RegType
DIM inX AS RegTypeX, outX AS RegTypeX
DIM inAry(0 TO 7) AS INTEGER, outAry(0 TO 7) AS INTEGER
DIM inAryX(0 TO 9) AS INTEGER, outAryX(0 TO 9) AS INTEGER

' 1. CALL INTERRUPT (INT 33h AX=0 Reset Mouse)
inR.ax = 0
CALL INTERRUPT(&H33, inR, outR)
PRINT ""MRESET:""; outR.ax; outR.bx

' 2. CALL INTERRUPTX (INT 33h AX=4 SetPos, AX=3 GetStatus)
inX.ax = 4: inX.cx = 300: inX.dx = 120
CALL INTERRUPTX(&H33, inX, outX)
inX.ax = 3
CALL INTERRUPTX(&H33, inX, outX)
PRINT ""MPOS:""; outX.cx; outX.dx

' 3. CALL INT86OLD (INT 33h AX=3)
inAry(0) = 3
CALL INT86OLD(&H33, inAry(), outAry())
PRINT ""OLD:""; outAry(2); outAry(3)

' 4. CALL INT86XOLD (INT 21h AH=19h Get Current Drive -> 2 = C:)
inAryX(0) = &H1900
CALL INT86XOLD(&H21, inAryX(), outAryX())
PRINT ""DRV:""; (outAryX(0) AND &HFF)

' 5. CALL ABSOLUTE
DEF SEG = &H7000
POKE 0, &HCB ' RETF
CALL ABSOLUTE(0)
DEF SEG
PRINT ""ABS:OK""
END";
            var prog = QBasicParser.Parse(bas, "QBBITEST.BAS");
            Assert.Contains("C:\\UTILS\\QB45\\BAS\\QB.BI", prog.IncludedFiles);
            Assert.True(prog.UserTypes.ContainsKey("REGTYPE"));
            Assert.True(prog.UserTypes.ContainsKey("REGTYPEX"));

            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string screen = host.Screen.SnapshotPlainText();
            Assert.Contains("MRESET:-1  2", screen);
            Assert.Contains("MPOS: 300  120", screen);
            Assert.Contains("OLD: 300  120", screen);
            Assert.Contains("DRV: 2", screen);
            Assert.Contains("ABS:OK", screen);
        }

        [Fact]
        public void Wetspot2_MultiModule_IncludeAndMetacommands_Parse()
        {
            string dir = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2";
            if (!Directory.Exists(dir)) return;
            var res = new DictionaryBasSourceResolver();
            foreach (var f in Directory.GetFiles(dir))
                if (!f.EndsWith(".BIN", StringComparison.OrdinalIgnoreCase))
                    res.Add(Path.GetFileName(f), Cp437.DecodeBasBytes(File.ReadAllBytes(f)));
            res.TryReadText("WETSPOT2.BAS", out string main);
            var prog = QBasicParser.Parse(main, "WETSPOT2.BAS", res);
            Assert.True(prog.Modules.Count >= 3, "modules: " + prog.Modules.Count);
            Assert.Contains(prog.MetaCommands, m => m.Directive == "DYNAMIC");
            Assert.Contains(prog.MetaCommands, m => m.Directive == "INCLUDE" && m.Resolved);
            Assert.DoesNotContain(prog.ParseWarnings, w => w.Contains("Undefined", StringComparison.OrdinalIgnoreCase));
        }

        private static byte[] BuildMinimalSmf() => new byte[]
        {
            0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 0, 0x78, // MThd, fmt 0, 1 trk, 120 tpq
            0x4D, 0x54, 0x72, 0x6B, 0, 0, 0, 12,                     // MTrk, len 12
            0x00, 0x90, 0x3C, 0x64,                                  // delta 0, NoteOn C4 vel 100
            0x78, 0x80, 0x3C, 0x00,                                  // delta 120, NoteOff C4
            0x00, 0xFF, 0x2F, 0x00                                   // End of track
        };

        [Fact]
        public void MidiSequence_And_VirtualEms_Work()
        {
            Assert.True(MidiSequence.TryParse(BuildMinimalSmf(), out var seq));
            Assert.True(seq.Events.Count >= 2);
            Assert.True(seq.DurationMs > 0);
            Assert.Equal(seq.Events.Count * 4, seq.ToFlatArray().Length);

            var ems = new VirtualEms();
            int ax = 0x4000, bx = 0, dx = 0;
            ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);

            ax = 0x4100;
            ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0xD000, bx);

            ax = 0x4300; bx = 4;
            ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);
            int h = dx;

            ax = 0x4400; bx = 0; dx = h; // map logical 0 -> physical 0
            ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);

            ems.Write(0xD0005, 0x5A);
            Assert.Equal(0x5A, ems.Read(0xD0005));

            ax = 0x4500; dx = h;
            ems.Int67(ref ax, ref bx, ref dx);
            Assert.Equal(0, (ax >> 8) & 0xFF);
        }

        [Fact]
        public void X86Cpu_Wetspot2_BlastPset_WritesPixel()
        {
            string resPath = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2/RESOURCE.BIN";
            if (!File.Exists(resPath)) return;
            byte[] res = File.ReadAllBytes(resPath);
            // AsmCode(0..8) lengths = 19,16,17,32,14,14,12,30,35 => offset 189, AsmCode(9) BlastPset = 44 bytes
            byte[] ram = new byte[0x100000];
            Array.Copy(res, 189, ram, 0x60000, 44);
            var cpu = new X86Cpu
            {
                Read8 = (seg, off) => ram[((seg & 0xFFFF) * 16 + (off & 0xFFFF)) & 0xFFFFF],
                Write8 = (seg, off, v) => ram[((seg & 0xFFFF) * 16 + (off & 0xFFFF)) & 0xFFFFF] = v
            };
            // BlastPset(BYVAL Segment, BYVAL Offset, BYVAL x, BYVAL y, BYVAL col)
            Assert.True(cpu.CallFar(0x6000, 0, 0x8F00, 0xFFFE, new[] { 0xA000, 0, 10, 20, 42 }));
            Assert.Equal(42, ram[0xA0000 + 20 * 320 + 10]);
        }

        [Fact]
        public async Task Wetspot2_InitGame_LoadMidi_And_PlayMidi_Work()
        {
            string dir = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2";
            if (!Directory.Exists(dir)) return;

            var host = new ScriptedTestHost();
            foreach (var f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f).ToUpperInvariant();
                if (name.EndsWith(".BIN"))
                    host.FileSystem.WriteFile($"C:\\QBASIC\\{name}", File.ReadAllBytes(f), "Data");
                else
                    host.FileSystem.WriteTextFile($"C:\\QBASIC\\{name}", Cp437.DecodeBasBytes(File.ReadAllBytes(f)), "Program");
            }

            // Synthesize minimal WETSPOT2.CFG (BasePort=&H220, Channel=1, Volume=15, soundon=1, musicon=1, etc.)
            var cfg = new byte[128];
            BitConverter.GetBytes((short)0x220).CopyTo(cfg, 0);
            BitConverter.GetBytes((short)1).CopyTo(cfg, 2);
            BitConverter.GetBytes((short)15).CopyTo(cfg, 4);
            BitConverter.GetBytes((short)(-1)).CopyTo(cfg, 6);
            BitConverter.GetBytes((short)(-1)).CopyTo(cfg, 8);
            host.FileSystem.WriteFile("C:\\QBASIC\\WETSPOT2.CFG", cfg, "Data");
            host.FileSystem.WriteFile("C:\\QBASIC\\TEST.MID", BuildMinimalSmf(), "Data");
            host.FileSystem.WriteFile("C:\\QBASIC\\WETSPOT2.WWD", new byte[] { (byte)'W', (byte)'2', (byte)'W', (byte)'D', 0xFE, 1, 0 }, "Data");
            var spritesBload = new byte[32];
            spritesBload[0] = 0xFD; spritesBload[5] = 0x10;
            host.FileSystem.WriteFile("C:\\QBASIC\\SPRITES.BIN", spritesBload, "Data");

            string driver = """
'$INCLUDE: 'WETSPOT2.BI'
DIM SHARED AsmCode(16) AS STRING, EnemyPal(2) AS STRING * 240
DIM SHARED kbcontrol(128) AS INTEGER, kbmatrix(128) AS INTEGER
DIM SHARED SoundLen(18) AS INTEGER
DIM SHARED EMShdl AS INTEGER, EMSseg AS INTEGER
DIM SHARED BasePort%, Channel%, Volume, soundon, musicon, SBMIDIok
DIM SHARED MIDISegment%, MIDIOffset%
DIM SHARED Game AS GameType
Game.soundon = TRUE
Game.musicon = TRUE
res% = InitGame
PRINT "INIT="; res%
DIM midiBuf(100) AS INTEGER
MIDISegment% = VARSEG(midiBuf(0))
MIDIOffset% = VARPTR(midiBuf(0))
LoadMIDI "TEST.MID", MIDISegment%, MIDIOffset%
PRINT "MIDIERR="; MIDI.ERROR
PlayMIDI MIDISegment%, MIDIOffset%
StopMIDI
END
""";
            host.FileSystem.WriteTextFile("C:\\QBASIC\\HARNESS.BAS", driver, "Program");
            var prog = QBasicParser.Parse(driver, "HARNESS.BAS", new VfsBasSourceResolver(host.FileSystem));
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            string screen = host.Screen.SnapshotPlainText();
            var v80 = host.Memory.GetInterruptVector(0x80);
            var initFn = prog.Procedures["INITGAME"];
            string stmts = ""; void Walk(IEnumerable<BasStatement> bs) { foreach (var b in bs) { if (b.SourcePreview.Contains("ABSOLUTE", StringComparison.OrdinalIgnoreCase) || b.SourcePreview.Contains("InitGame = 5", StringComparison.OrdinalIgnoreCase)) stmts += $"{b.SourceLine}:{b.GetType().Name}({b.SourcePreview})\n"; if (b is IfStmt ifs) { foreach (var br in ifs.Branches) Walk(br.Statements); } } } Walk(initFn.Body);
            Assert.True(screen.Contains("INIT= 0"), $"v80={v80.Segment:X4}:{v80.Offset:X4} Logs={string.Join(";", host.Logs)} Stmts=\n{stmts} " + $"Status={interp.Status} Err={interp.ErrorMessage}\nScreen:\n{screen}\nWarnings:\n{string.Join(" | ", prog.ParseWarnings)}");
            Assert.Contains("MIDIERR= 0", screen);
            Assert.True(host.PlayedMidis.Count > 0, $"MidiStart={host.Memory.Audio.MidiStartCount} Song={host.Memory.Audio.MidiSongSegment:X4}:{host.Memory.Audio.MidiSongOffset:X4} Playing={host.Memory.Audio.MidiPlaying}");
            Assert.True(host.MidiStops >= 1);
        }

        [Fact]
        public async Task Wetspot2_FullStartup_RunsWithoutError5()
        {
            string dir = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2";
            if (!Directory.Exists(dir)) return;

            var host = new ScriptedTestHost();
            foreach (var f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f).ToUpperInvariant();
                if (name.EndsWith(".BIN"))
                    host.FileSystem.WriteFile($"C:\\QBASIC\\{name}", File.ReadAllBytes(f), "Data");
                else
                    host.FileSystem.WriteTextFile($"C:\\QBASIC\\{name}", Cp437.DecodeBasBytes(File.ReadAllBytes(f)), "Program");
            }

            // Synthesize minimal WETSPOT2.CFG
            var cfg = new byte[128];
            BitConverter.GetBytes((short)0x220).CopyTo(cfg, 0);
            BitConverter.GetBytes((short)1).CopyTo(cfg, 2);
            BitConverter.GetBytes((short)15).CopyTo(cfg, 4);
            BitConverter.GetBytes((short)(-1)).CopyTo(cfg, 6);
            BitConverter.GetBytes((short)(-1)).CopyTo(cfg, 8);
            host.FileSystem.WriteFile("C:\\QBASIC\\WETSPOT2.CFG", cfg, "Data");
            host.FileSystem.WriteFile("C:\\QBASIC\\WETSPOT2.WWD", new byte[] { (byte)'W', (byte)'2', (byte)'W', (byte)'D', 0xFE, 1, 0 }, "Data");
            var spritesBload = new byte[32];
            spritesBload[0] = 0xFD; spritesBload[5] = 0x10;
            host.FileSystem.WriteFile("C:\\QBASIC\\SPRITES.BIN", spritesBload, "Data");

            string main = Cp437.DecodeBasBytes(File.ReadAllBytes(Path.Combine(dir, "WETSPOT2.BAS")));
            // Comment out ON ERROR so real exception surfaces with line and stack trace
            main = main.Replace("ON ERROR GOTO ErrorHandler", "' ON ERROR GOTO ErrorHandler");
            var prog = QBasicParser.Parse(main, "WETSPOT2.BAS", new VfsBasSourceResolver(host.FileSystem));
            var interp = new QBasicInterpreter(prog, host);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            try
            {
                await interp.RunAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            string screen = host.Screen.SnapshotPlainText();
            Assert.True(interp.Status != ExecutionStatus.Error,
                $"Status={interp.Status}\nErr={interp.ErrorMessage}\nBasLine={interp.CurrentBasLine}\nScreen:\n{screen}");
            Assert.DoesNotContain("error code #5", screen, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Wetspot2_PaletteFadeAndLogoColors_MatchSourcePalette()
        {
            string dir = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2";
            if (!Directory.Exists(dir)) return;

            var host = new ScriptedTestHost();
            foreach (var f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f).ToUpperInvariant();
                if (name.EndsWith(".BIN"))
                    host.FileSystem.WriteFile($"C:\\QBASIC\\{name}", File.ReadAllBytes(f), "Data");
                else
                    host.FileSystem.WriteTextFile($"C:\\QBASIC\\{name}", Cp437.DecodeBasBytes(File.ReadAllBytes(f)), "Program");
            }

            string driver = """
'$INCLUDE: 'WETSPOT2.BI'
DIM SHARED AsmCode(16) AS STRING, EnemyPal(2) AS STRING * 240
DIM SHARED kbcontrol(128) AS INTEGER, kbmatrix(128) AS INTEGER
DIM SHARED SoundLen(18) AS LONG
DIM SHARED EMShdl AS INTEGER, EMSseg AS INTEGER
DIM SHARED BasePort%, Channel%, Volume, soundon, musicon, SBMIDIok
DIM SHARED Game AS GameType
SCREEN 13
FOR i = 0 TO 63
  MID$(pal, (i * 3) + 1, 1) = CHR$(0)
  MID$(pal, (i * 3) + 2, 1) = CHR$(i)
  MID$(pal, (i * 3) + 3, 1) = CHR$(0)
  MID$(pal, (i * 3) + 193, 1) = CHR$(i)
  MID$(pal, (i * 3) + 194, 1) = CHR$(63)
  MID$(pal, (i * 3) + 195, 1) = CHR$(i)
NEXT i
MID$(pal, 385, 384) = STRING$(384, 0)
Fade 0
Fade 1
PalGet 10, rr, gg, bb
PRINT "LOGO10="; rr; gg; bb
PalGet 84, rr, gg, bb
PRINT "LOGO84="; rr; gg; bb
OPEN "RESOURCE.BIN" FOR BINARY AS #2
GET #2, 4034, pal
CLOSE #2
Fade 0
Fade 1
PalGet 1, rr, gg, bb
PRINT "TITLE1="; rr; gg; bb
PalGet 255, rr, gg, bb
PRINT "TITLE255="; rr; gg; bb
END
""";
            host.FileSystem.WriteTextFile("C:\\QBASIC\\PALDIAG.BAS", driver, "Program");
            var prog = QBasicParser.Parse(driver, "PALDIAG.BAS", new VfsBasSourceResolver(host.FileSystem));
            var interp = new QBasicInterpreter(prog, host);
            await Task.Run(() => interp.RunAsync(CancellationToken.None));

            string screen = host.Screen.SnapshotPlainText();
            Assert.NotEqual(ExecutionStatus.Error, interp.Status);
            // Logo green ramp (index 10 -> 0, 10, 0) and green-to-white ramp (index 84 -> 20, 63, 20)
            Assert.True(screen.Contains("LOGO10= 0  10  0"), $"Screen:\n{screen}");
            Assert.True(screen.Contains("LOGO84= 20  63  20"), $"Screen:\n{screen}");
            // Title palette from RESOURCE.BIN @ 4034 (index 1 -> grey 10,10,10; index 255 -> red 63,0,0)
            Assert.True(screen.Contains("TITLE1= 10  10  10"), $"Screen:\n{screen}");
            Assert.True(screen.Contains("TITLE255= 63  0  0"), $"Screen:\n{screen}");
            Assert.Equal((byte)0, host.Screen.GetPaletteColor(0).R);
            Assert.Equal((byte)40, host.Screen.GetPaletteColor(1).R);
            Assert.Equal((byte)252, host.Screen.GetPaletteColor(255).R);
            Assert.Equal((byte)0, host.Screen.GetPaletteColor(255).G);
            Assert.Equal((byte)0, host.Screen.GetPaletteColor(255).B);
        }

        [Fact]
        public async Task EmsBload_WritesToEmsNotVram_And_PaletteVersionTracksSeparately()
        {
            var host = new ScriptedTestHost();
            // Create a synthetic BSAVE payload of 64 bytes with recognizable pattern
            byte[] bsave = new byte[7 + 64];
            bsave[0] = 0xFD;
            bsave[5] = 64;
            for (int i = 0; i < 64; i++) bsave[7 + i] = (byte)(i + 10);
            host.FileSystem.WriteFile("C:\\QBASIC\\TILE.BIN", bsave, "Data");

            string src = """
SCREEN 13
DIM InRegs AS RegTypeX, OutRegs AS RegTypeX
InRegs.ax = &H4300: InRegs.bx = 4
CALL INTERRUPTX(&H67, InRegs, OutRegs)
hdl% = OutRegs.dx
InRegs.ax = &H4400: InRegs.bx = 0: InRegs.dx = hdl%
CALL INTERRUPTX(&H67, InRegs, OutRegs)
DEF SEG = &HD000
BLOAD "TILE.BIN", 0
e0% = PEEK(0): e5% = PEEK(5)
DEF SEG = &HA000
v0% = PEEK(0)
PRINT "EMS0="; e0%; "EMS5="; e5%
PRINT "VRAM0="; v0%
END
""";
            var prog = QBasicParser.Parse(src, "EMSBLOAD.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            string screen = host.Screen.SnapshotPlainText();
            Assert.Contains("EMS0= 10", screen);
            Assert.Contains("EMS5= 15", screen);
            Assert.Contains("VRAM0= 0", screen);

            long pvBefore = host.Screen.PixelVersion;
            long palBefore = host.Screen.PaletteVersion;
            host.Screen.SetPaletteColor(10, 120, 60, 30);
            Assert.Equal(palBefore + 1, host.Screen.PaletteVersion);
            Assert.Equal(pvBefore + 1, host.Screen.PixelVersion);
            Assert.True(host.Config.SoundCardEnabled);
            Assert.InRange(host.Config.SoundCardVolume, 0.0, 1.0);
        }

        [Fact]
        public void InkeyInputAnalyzer_DetectsProgramSpecificInkeyKeys()
        {
            var crazy = QBasicParser.Parse(SamplePrograms.LoadCrazyKnightSource(), "CRAZYKNT.BAS");
            var crazyKeys = InkeyInputAnalyzer.Analyze(crazy);
            Assert.Contains(crazyKeys, k => k.KeyValue == "1");
            Assert.Contains(crazyKeys, k => k.KeyValue == "6");
            Assert.Contains(crazyKeys, k => k.KeyValue == " ");

            string sample3d = """
            DO
              K$ = UCASE$(INKEY$)
              SELECT CASE K$
                CASE "A": x = 1
                CASE "+": x = 2
                CASE "-": x = 3
                CASE CHR$(0) + "H": y = 1
              END SELECT
              IF INSTR("YN", K$) > 0 THEN EXIT DO
            LOOP
            """;
            var prog3d = QBasicParser.Parse(sample3d, "TEST3D.BAS");
            var keys3d = InkeyInputAnalyzer.Analyze(prog3d);
            Assert.Contains(keys3d, k => k.KeyValue == "A");
            Assert.Contains(keys3d, k => k.KeyValue == "+");
            Assert.Contains(keys3d, k => k.KeyValue == "-");
            Assert.Contains(keys3d, k => k.KeyValue == "ArrowUp");
            Assert.Contains(keys3d, k => k.KeyValue == "Y");
            Assert.Contains(keys3d, k => k.KeyValue == "N");
        }

        [Fact]
        public async Task BasPackageImporter_PreservesOriginalBasAndZipBytes()
        {
            byte[] basBytes = System.Text.Encoding.ASCII.GetBytes("PRINT \"HELLO\"\r\n");
            using var zipMs = new MemoryStream();
            using (var arch = new System.IO.Compression.ZipArchive(zipMs, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                var e = arch.CreateEntry("HELLO.BAS");
                using var es = e.Open();
                es.Write(basBytes, 0, basBytes.Length);
            }
            byte[] zipBytes = zipMs.ToArray();

            var vfs = new VirtualFileSystem();
            var res = await BasPackageImporter.ImportAsync(
                new[] { new RawUploadedFile { FileName = "hello_pkg.zip", Bytes = zipBytes } },
                vfs);

            Assert.NotNull(res.PrimaryProgram);
            Assert.Equal("hello_pkg.zip", res.PrimaryProgram.SourceZipFileName);
            Assert.Equal(zipBytes, res.PrimaryProgram.SourceZipBytes);
            Assert.Equal(basBytes, res.PrimaryProgram.OriginalSourceBytes);
        }

        [Fact]
        public async Task QBasicInterpreter_TurboAndCpuPacing_RunFastAndAccurate()
        {
            string bas = """
            s& = 0
            FOR i% = 1 TO 10000
              s& = s& + i%
            NEXT i%
            PRINT "SUM="; s&
            """;
            var prog = QBasicParser.Parse(bas, "BENCH.BAS");

            var turboHost = new ScriptedTestHost();
            turboHost.Config.CpuProfileId = CpuProfileId.ModernTurbo;
            var turboInterp = new QBasicInterpreter(prog, turboHost);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await turboInterp.RunAsync(CancellationToken.None);
            sw.Stop();
            Assert.Equal(ExecutionStatus.Completed, turboInterp.Status);
            Assert.Contains("SUM= 50005000", turboHost.Screen.SnapshotPlainText());
            Assert.True(sw.ElapsedMilliseconds < 1500, $"Turbo 10k loop took {sw.ElapsedMilliseconds}ms");

            // Clocked 486DX2 (8500 SPS) vs 386DX (3200 SPS) on 1500 statements (~180ms vs ~460ms)
            string smallBas = "FOR i% = 1 TO 600: x% = x% + 1: NEXT i%";
            var smallProg = QBasicParser.Parse(smallBas, "PACE.BAS");

            var host386 = new ScriptedTestHost();
            host386.Config.CpuProfileId = CpuProfileId.Intel386Dx33;
            var sw386 = System.Diagnostics.Stopwatch.StartNew();
            await new QBasicInterpreter(smallProg, host386).RunAsync(CancellationToken.None);
            sw386.Stop();

            var host486 = new ScriptedTestHost();
            host486.Config.CpuProfileId = CpuProfileId.Intel486Dx266;
            var sw486 = System.Diagnostics.Stopwatch.StartNew();
            await new QBasicInterpreter(smallProg, host486).RunAsync(CancellationToken.None);
            sw486.Stop();

            Assert.True(sw386.ElapsedMilliseconds > sw486.ElapsedMilliseconds,
                $"Expected 386 ({sw386.ElapsedMilliseconds}ms) > 486 ({sw486.ElapsedMilliseconds}ms)");
        }

        [Fact]
        public async Task SetupBas_DetectsSoundBlaster16_Opl_Dma_Mpu401_Ems_And_SbMidi()
        {
            // Verify direct OPL2/OPL3, MPU-401, DSP v4.05, and BLASTER env var emulation
            var audio = new VirtualAudioHardware();
            audio.Reset();

            // AdLib / OPL2 timer-1 detection sequence (same as SETUP.BAS DetectCard)
            audio.OutPort(0x388, 0x04); audio.OutPort(0x389, 0x60);
            audio.OutPort(0x388, 0x04); audio.OutPort(0x389, 0x80);
            Assert.Equal(0x00, audio.InPort(0x388).Value & 0xE0);
            audio.OutPort(0x388, 0x02); audio.OutPort(0x389, 0xFF);
            audio.OutPort(0x388, 0x04); audio.OutPort(0x389, 0x21);
            byte status = 0;
            for (int i = 0; i < 10; i++) status = audio.InPort(0x388).Value;
            Assert.Equal(0xC0, status & 0xE0);
            audio.OutPort(0x388, 0x04); audio.OutPort(0x389, 0x60);
            audio.OutPort(0x388, 0x04); audio.OutPort(0x389, 0x80);
            Assert.Equal(0x00, audio.InPort(0x388).Value & 0xE0);

            // MPU-401 UART mode ACK
            audio.OutPort(0x331, 0xFF);
            Assert.Equal(0x00, audio.InPort(0x331).Value & 0x80);
            Assert.Equal(0xFE, audio.InPort(0x330).Value);
            audio.OutPort(0x331, 0x3F);
            Assert.Equal(0xFE, audio.InPort(0x330).Value);
            Assert.True(audio.MpuUartMode);

            // SB16 DSP version 4.05
            audio.OutPort(0x226, 1); audio.OutPort(0x226, 0);
            Assert.Equal(0xAA, audio.InPort(0x22A).Value);
            audio.OutPort(0x22C, 0xE1);
            Assert.Equal(4, audio.InPort(0x22A).Value);
            Assert.Equal(5, audio.InPort(0x22A).Value);

            // ENVIRON$("BLASTER")
            var lib = new QBasicLibrary();
            var blaster = lib.InvokeFunction("ENVIRON$", new[] { QBasicValue.FromString("BLASTER") }, new ScriptedTestHost(), new QBasicFileManager(new VirtualFileSystem()));
            Assert.Contains("A220", blaster.AsString());
            Assert.Contains("D1", blaster.AsString());
            Assert.Contains("P330", blaster.AsString());

            // End-to-end SETUP.BAS hardware detection check
            string setupPath = "/home/antigravity/upload/b7ec59a9-c4fb-459e-ae23-c6ed999ba731/w2/SETUP.BAS";
            if (!File.Exists(setupPath)) return;

            var host = new ScriptedTestHost();
            string src = Cp437.DecodeBasBytes(File.ReadAllBytes(setupPath));
            var prog = QBasicParser.Parse(src, "SETUP.BAS", new VfsBasSourceResolver(host.FileSystem));
            var interp = new QBasicInterpreter(prog, host);

            using var cts = new CancellationTokenSource();
            var runTask = Task.Run(() => interp.RunAsync(cts.Token));

            // Wait for SETUP.BAS Init to complete hardware probing and draw menu
            bool ready = await WaitForScreenTextAsync(host.Screen, "Sound menu", TimeSpan.FromSeconds(3));
            string screen = host.Screen.SnapshotPlainText();
            cts.Cancel();
            bool exited = await Task.WhenAny(runTask, Task.Delay(1000)) == runTask;
            Assert.True(exited, $"RunAsync hung on cancel! Line={interp.CurrentBasLine} Status={interp.Status} Err={interp.ErrorMessage}\nScreen:\n{screen}");

            Assert.True(screen.Contains("A sound card is available"), $"Screen:\n{screen}");
            Assert.True(ready, $"Expected SETUP.BAS main menu (past EMS & SBMIDI checks). Status={interp.Status} Err={interp.ErrorMessage}\nScreen:\n{screen}");
            Assert.Contains("Sound card base address: 220h", screen);
            Assert.Contains("DMA channel: 1", screen);
            Assert.True(screen.Contains("EMS page frame located at D000h"), $"Actual screen:\n{screen}");
            Assert.Contains("Joystick not detected", screen);
            Assert.DoesNotContain("Sound card not available", screen);
            Assert.DoesNotContain("Unable to detect the SBMIDI driver", screen);
        }

        [Fact]
        public async Task DeBuildBas_AndQuickBasicFeatures_Isr9_DosFind_Pit_BinaryIo_MidAssign_ViewScreen_Work()
        {
            // Part A: Test all DEBUILD.BAS subsystems in concert (SETMEM, INT 21h 48h/49h/25h/35h/19h/47h/1Ah/4Eh/4Fh,
            // POKEd 42-byte ISR 9 handler, GetPIT& via OUT &H43/INP(&H40), STATIC locals, STRING * N, MID$=,
            // CVL/MKL$, binary OPEN/PUT#/SEEK#/GET#, VIEW SCREEN clipping, and UDT copy assignment).
            var host = new ScriptedTestHost();
            host.FileSystem.WriteFile("C:\\QBASIC\\LEVEL1.DN1", new byte[23040], "Data");
            host.FileSystem.WriteFile("C:\\QBASIC\\DATA\\TILES.DN1", new byte[128], "Data");

            string harness = @"DEFINT A-Z
'$INCLUDE: 'C:\UTILS\QB45\BAS\QB.BI'
TYPE BoxType
  iX AS INTEGER
  iY AS INTEGER
END TYPE
DIM gBoxes(1 TO 2) AS BoxType
gBoxes(1).iX = 42 : gBoxes(1).iY = 99
DIM uCopy AS BoxType
uCopy = gBoxes(1)
PRINT ""UDT:""; uCopy.iX; uCopy.iY

' Fixed-length string + INT 21h AH=19h / AH=47h (GetCurrentPath$)
DIM uIn AS RegTypeX, uOut AS RegTypeX
DIM sPathZ AS STRING * 64
uIn.ax = &H1900
CALL INTERRUPTX(&H21, uIn, uOut)
iDrv = uOut.ax AND &HFF
uIn.ax = &H4700 : uIn.dx = iDrv + 1 : uIn.si = VARPTR(sPathZ) : uIn.ds = VARSEG(sPathZ)
CALL INTERRUPTX(&H21, uIn, uIn)
iNull = INSTR(sPathZ, CHR$(0))
PRINT ""PATH:""; CHR$(65 + iDrv) + "":\"" + LEFT$(sPathZ, iNull - 1) + ""\""

' INT 21h AH=1Ah + AH=4Eh/4Fh (FindFirst/FindNext) + SADD + CVL + MID$=
DIM sDta AS STRING * 44, sMaskZ AS STRING, sOut AS STRING, sName AS STRING
uIn.ax = &H1A00 : uIn.dx = VARPTR(sDta) : uIn.ds = -1
CALL INTERRUPTX(&H21, uIn, uOut)
sMaskZ = ""C:\QBASIC\*.*"" + CHR$(0)
uIn.ax = &H4E00 : uIn.cx = &H10 : uIn.dx = SADD(sMaskZ) : uIn.ds = -1
CALL INTERRUPTX(&H21, uIn, uOut)
DO WHILE (uOut.flags AND 1) = 0
  iN = INSTR(31, sDta, CHR$(0))
  sName = MID$(sDta, 31, iN - 31)
  lSz& = CVL(MID$(sDta, 27, 4))
  iAt = ASC(MID$(sDta, 22, 1))
  PRINT ""FIND:""; sName; lSz&; iAt
  uIn.ax = &H4F00
  CALL INTERRUPTX(&H21, uIn, uOut)
LOOP

' MID$ statement mutation
sBuf$ = ""HELLO WORLD""
MID$(sBuf$, 7, 5) = ""QBAS!""
PRINT ""MID:""; sBuf$

' Binary OPEN / PUT# / SEEK# / GET# / LOF
h = FREEFILE
OPEN ""C:\QBASIC\BIN.DAT"" FOR BINARY AS #h
v1 = 1234 : v2 = -5678
PUT #h, , v1 : PUT #h, , v2
SEEK #h, 3
GET #h, , vRead
PRINT ""BIN:""; vRead; LOF(h)
CLOSE #h

' PIT Timer via PEEK(&H46C..&H46E) + OUT &H43 + INP(&H40)
DEF SEG = 0
lT1& = PEEK(&H46C) + (PEEK(&H46D) * &H100&) + (PEEK(&H46E) * &H10000)
OUT &H43, &H4
lo1 = INP(&H40) : hi1 = &HFF - INP(&H40)
lPit1& = lT1& * &H100& + hi1
PRINT ""PIT:""; (lPit1& > 0)
DEF SEG

' Install ISR 9 via SETMEM + INT 21h AH=48h + POKE machine code + AH=2509h
PRINT ""ISR:""; TestIsr9%(-1)
PRINT ""KEYA:""; TestIsr9%(&H1E)
PRINT ""UNISR:""; TestIsr9%(-2)

' VIEW SCREEN clipping in SCREEN 7
SCREEN 7
VIEW SCREEN (10, 10)-(20, 20)
LINE (0, 0)-(40, 40), 12, BF
VIEW SCREEN (0, 0)-(319, 199)
END

FUNCTION TestIsr9% (code AS INTEGER)
  STATIC segIsr AS INTEGER, oldSeg AS INTEGER, oldOfs AS INTEGER
  DIM rIn AS RegTypeX, rOut AS RegTypeX, dummy AS LONG
  IF code = -1 THEN
    dummy = SETMEM(-256)
    rIn.ax = &H4800 : rIn.bx = 11
    CALL INTERRUPTX(&H21, rIn, rOut)
    segIsr = rOut.ax
    DEF SEG = segIsr
    FOR k = 0 TO 128 : POKE k, 0 : NEXT k
    FOR k = 0 TO 41
      POKE 129 + k, VAL(""&H"" + MID$(""FA9C5053E460B401A8807404B400247F88C3B7002E8827E4610C80E661247FE661B020E6205B589DFBCF"", 1 + k * 2, 2))
    NEXT k
    rIn.ax = &H3509 : CALL INTERRUPTX(&H21, rIn, rOut)
    oldSeg = rOut.es : oldOfs = rOut.bx
    rIn.ax = &H2509 : rIn.ds = segIsr : rIn.dx = 129 : CALL INTERRUPTX(&H21, rIn, rOut)
    DEF SEG
    TestIsr9% = -1
  ELSEIF code = -2 THEN
    rIn.ax = &H2509 : rIn.ds = oldSeg : rIn.dx = oldOfs : CALL INTERRUPTX(&H21, rIn, rOut)
    rIn.ax = &H4900 : rIn.es = segIsr : CALL INTERRUPTX(&H21, rIn, rOut)
    segIsr = 0 : dummy = SETMEM(650000)
    TestIsr9% = -1
  ELSE
    DEF SEG = segIsr
    TestIsr9% = (PEEK(code) <> 0)
    DEF SEG
  END IF
END FUNCTION";

            // Hold Set-1 scancode 0x1E ('A') down before running so ISR 9 reports KEYA:-1!
            host.Memory.SetKeyScanCode(0x1E, true);
            var prog = QBasicParser.Parse(harness, "DEBUILD_FEATURES.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string scr = host.Screen.SnapshotPlainText();
            // Note: SCREEN 7 cleared text at the end, so verify VIEW SCREEN clipping directly on pixels!
            Assert.Equal(0, host.Screen.GetVisualPixelColor(5, 5));   // Clipped outside (10,10)-(20,20)
            Assert.Equal(12, host.Screen.GetVisualPixelColor(15, 15)); // Drawn inside (10,10)-(20,20)
            Assert.Equal(0, host.Screen.GetVisualPixelColor(25, 25));  // Clipped outside (10,10)-(20,20)
            // Verify ISR 9 was cleanly uninstalled
            Assert.Equal(0, host.Memory.CustomIsr9Segment);
            // Verify binary file written
            Assert.True(host.FileSystem.TryGetFile("C:\\QBASIC\\BIN.DAT", out var binFile));
            Assert.Equal(4, binFile.Content.Length);
            Assert.Equal(-5678, BitConverter.ToInt16(binFile.Content, 2));

            // Re-run without SCREEN 7 at the end to assert every printed line!
            string textOnlyHarness = harness.Substring(0, harness.IndexOf("' VIEW SCREEN clipping", StringComparison.Ordinal)) + "END\n" +
                                     harness.Substring(harness.IndexOf("FUNCTION TestIsr9%", StringComparison.Ordinal));
            var host2 = new ScriptedTestHost();
            host2.FileSystem.WriteFile("C:\\QBASIC\\LEVEL1.DN1", new byte[23040], "Data");
            host2.FileSystem.WriteFile("C:\\QBASIC\\DATA\\TILES.DN1", new byte[128], "Data");
            host2.Memory.SetKeyScanCode(0x1E, true);
            var interp2 = new QBasicInterpreter(QBasicParser.Parse(textOnlyHarness, "DEBUILD_TEXT.BAS"), host2);
            await interp2.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, interp2.Status);
            string outText = host2.Screen.SnapshotPlainText();
            Assert.Contains("UDT: 42  99", outText);
            Assert.Contains("PATH:C:\\QBASIC\\", outText);
            Assert.True(outText.Contains("FIND:DATA 0  16"), string.Join("|", outText.Split((char)10).Select(l => l.TrimEnd()).Where(l => l.Length > 0)) + interp2.ErrorMessage);
            Assert.Contains("FIND:LEVEL1.DN1 23040  32", outText);
            Assert.Contains("MID:HELLO QBAS!", outText);
            Assert.Contains("BIN:-5678  4", outText);
            Assert.Contains("PIT:-1", outText);
            Assert.Contains("ISR:-1", outText);
            Assert.Contains("KEYA:-1", outText);
            Assert.Contains("UNISR:-1", outText);

            // Part B: Parse and execute the full 5,760-line attached DEBUILD.BAS!
            string debuildPath = "/home/antigravity/upload/1893c80e-8ab1-4da2-a7fa-ecb856c00991/DEBUILD.BAS";
            if (!File.Exists(debuildPath)) return;

            string debuildSrc = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(debuildPath));
            var debuildProg = QBasicParser.Parse(debuildSrc, "DEBUILD.BAS");
            Assert.True(debuildProg.Procedures.Count >= 40, $"Expected >= 40 SUB/FUNCTIONs in DEBUILD.BAS, got {debuildProg.Procedures.Count}");
            Assert.Contains("C:\\UTILS\\QB45\\BAS\\QB.BI", debuildProg.IncludedFiles);
            Assert.True(debuildProg.UserTypes.ContainsKey("REGTYPEX"));
            Assert.True(debuildProg.UserTypes.ContainsKey("GUITYPE"));
            Assert.True(debuildProg.UserTypes.ContainsKey("CURSORTYPE"));

            var debuildTranspiled = QBasicToCSharpTranspiler.Transpile(debuildProg);
            Assert.True(debuildTranspiled.CSharpLines.Length > 3000);

            var debuildHost = new ScriptedTestHost();
            var debuildInterp = new QBasicInterpreter(debuildProg, debuildHost);
            await debuildInterp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, debuildInterp.Status);
            Assert.Null(debuildInterp.ErrorMessage);
            string debuildOut = debuildHost.Screen.SnapshotPlainText();
            // MouseInit% and GetKey%(cGetKeyInstall) MUST succeed; without Duke Nukem's external DEBUILD.DAT it prints "Failed to load external data." and cleanly uninstalls ISR9!
            Assert.DoesNotContain("Mouse required.", debuildOut);
            Assert.DoesNotContain("Failed to replace ISR9.", debuildOut);
            Assert.Contains("Failed to load external data.", debuildOut);
            Assert.Equal(0, debuildHost.Memory.CustomIsr9Segment);
        }

        [Fact]
        public async Task ShowTop10Fireworks_RandomizeTimerAndWaitVSync_LaunchesAndExpandsFireworks()
        {
            // 1) Repeated RANDOMIZE TIMER calls within the same second must yield varied draws (not stuck on truncated second)
            var lib = new QBasicLibrary();
            var samples = new List<double>();
            double fixedSecond = 52081.25;
            for (int i = 0; i < 60; i++)
            {
                lib.Randomize(fixedSecond);
                samples.Add(lib.InvokeFunction("RND", new List<QBasicValue> { QBasicValue.FromNumber(1) }, null, null).AsDouble());
            }
            Assert.True(samples.Distinct().Count() > 50, $"Expected >50 unique RND draws across 60 repeated RANDOMIZE TIMER calls, got {samples.Distinct().Count()}.");

            // 2) Verify WAIT &H3DA, 8, 8: WAIT &H3DA, 8 parses as WaitStmt and paces frames (not NoOpStmt)
            const string bas = @"
SCREEN 13
CONST MAXFIREWORKS = 3
TYPE FireWorkType
  x AS SINGLE
  y AS SINGLE
  ax AS SINGLE
  ay AS SINGLE
  time AS INTEGER
  col AS INTEGER
END TYPE
DIM FireWork(MAXFIREWORKS) AS FireWorkType
NumFW = 0
Launched = 0
FOR stepIdx = 1 TO 120
  RANDOMIZE TIMER
  IF INT(RND(1) * ((MAXFIREWORKS + 1) * 220)) < (70 - (NumFW * 10)) THEN
    IF NumFW < MAXFIREWORKS + 1 THEN
      NumFW = NumFW + 1
      Launched = Launched + 1
      FOR i = 0 TO MAXFIREWORKS
        IF FireWork(i).time = 0 THEN EXIT FOR
      NEXT i
      FireWork(i).x = INT(RND(1) * 100) + 110
      FireWork(i).y = 180
      FireWork(i).ax = (RND(1) * 2) - 1
      FireWork(i).ay = -(RND(1) * 1) - 3
      FireWork(i).time = 40
      PSET (INT(FireWork(i).x), INT(FireWork(i).y)), 10
    END IF
  END IF
  FOR i = 0 TO MAXFIREWORKS
    IF FireWork(i).time > 0 THEN
      FireWork(i).time = FireWork(i).time - 1
      IF FireWork(i).time = 0 THEN NumFW = NumFW - 1
    END IF
  NEXT i
NEXT stepIdx
PRINT ""LAUNCHED=""; Launched
";
            var prog = QBasicParser.Parse(bas, "FIREWORK_TEST.BAS");
            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            string output = host.Screen.SnapshotPlainText();
            Assert.Contains("LAUNCHED=", output);
            var match = System.Text.RegularExpressions.Regex.Match(output, @"LAUNCHED=\s*(\d+)");
            Assert.True(match.Success, $"Missing LAUNCHED count in output: {output}");
            int launched = int.Parse(match.Groups[1].Value);
            Assert.True(launched > 0, $"Expected ShowTop10-style loop to launch fireworks, got {launched}.");

            var waitProg = QBasicParser.Parse("WAIT &H3DA, 8, 8: WAIT &H3DA, 8", "WAIT_TEST.BAS");
            Assert.Equal(2, waitProg.MainStatements.Count(s => s is WaitStmt));
        }

        [Fact]
        public void ConsoleAppExporter_UploadedPrograms_CompileCleanlyAndEmbedBasResource()
        {
            string[] candidatePaths =
            {
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/PEEKING.BAS",
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/DEFSG_EX.BAS",
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/T2.BAS",
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/ANIMATE.BAS",
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/3DEXP2.BAS",
                "/home/antigravity/upload/62cdab28-3f29-4411-be85-53fc950d7989/WETSPOT.BAS"
            };
            var existing = candidatePaths.Where(File.Exists).ToList();
            if (existing.Count == 0) return;

            foreach (var fp in existing)
            {
                string fileName = Path.GetFileName(fp);
                string source = Cp437.DecodeBasBytes(File.ReadAllBytes(fp));
                var prog = QBasicParser.Parse(source, fileName);
                var transpiled = QBasicToCSharpTranspiler.Transpile(prog);
                string tempDir = Path.Combine(Path.GetTempPath(), "csharpBasInt_exp_" + Guid.NewGuid().ToString("N"));
                try
                {
                    ConsoleAppExporter.ExportToDirectory(tempDir, prog, transpiled, null);
                    string csprojPath = Path.Combine(tempDir, $"{transpiled.ProgramClassName}.csproj");
                    string csproj = File.ReadAllText(csprojPath);
                    Assert.Contains($"<EmbeddedResource Include=\"source\\{fileName}\" />", csproj);
                    Assert.Contains("drives\\**\\*", csproj);
                    Assert.True(File.Exists(Path.Combine(tempDir, "source", fileName)));

                    var psi = new ProcessStartInfo("dotnet", "build --nologo -v q")
                    {
                        WorkingDirectory = tempDir,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using var proc = Process.Start(psi);
                    string stdout = proc.StandardOutput.ReadToEnd();
                    string stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(30000);
                    Assert.True(proc.ExitCode == 0, $"{fileName} export failed to compile:\n{stdout}\n{stderr}");
                }
                finally
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public async Task TrackedImages_GetBsaveAndBload_ProducesBmpThumbnailsAndMemoryMetadata()
        {
            const string bas = @"
SCREEN 13
DIM SPR(40) AS INTEGER
LINE (0, 0)-(7, 7), 10, BF
LINE (1, 1)-(6, 6), 12, B
GET (0, 0)-(7, 7), SPR
PUT (20, 20), SPR, PSET
DEF SEG = VARSEG(SPR(0))
BSAVE ""TILE8.SPR"", VARPTR(SPR(0)), 68
BLOAD ""TILE8.SPR"", VARPTR(SPR(0))
DEF SEG
";
            var prog = QBasicParser.Parse(bas, "SPRITE_TRACK.BAS");
            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var images = interp.CaptureTrackedImages();
            Assert.Contains(images, i => i.Method == "GET" && i.VariableName == "SPR" && i.Width == 8 && i.Height == 8 && i.ThumbnailDataUrl != null && i.ThumbnailDataUrl.StartsWith("data:image/bmp;base64,"));
            Assert.Contains(images, i => i.Method == "BSAVE" && i.FileName == "TILE8.SPR" && i.HasBsaveHeader && i.ThumbnailDataUrl != null);
            Assert.Contains(images, i => i.Method == "BLOAD" && i.FileName == "TILE8.SPR" && i.VariableName == "SPR" && i.Width == 8 && i.Height == 8);
        }

        [Fact]
        public void VirtualAudioHardware_MidiAndPcmDma_RecordsRecentEventsAndChannels()
        {
            var ram = new byte[1024 * 1024];
            var audio = new VirtualAudioHardware { ReadPhysical = addr => (addr >= 0 && addr < ram.Length) ? ram[addr] : (byte)0 };

            // Minimal SMF format 0: 1 track, 480 TPQN, Note On ch 2, wait, Note Off ch 2, End of Track
            byte[] smf =
            {
                (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0,
                (byte)'M', (byte)'T', (byte)'r', (byte)'k', 0, 0, 0, 13,
                0x00, 0x92, 60, 100, // Ch 2 Note On
                0x83, 0x60, 0x82, 60, 0, // Delta 480 ticks, Ch 2 Note Off
                0x00, 0xFF, 0x2F, 0x00
            };
            Array.Copy(smf, 0, ram, 0x50100, smf.Length);
            audio.MidiSetSong(0x5000, 0x0100);
            Assert.True(audio.MidiPlay((seg, off) => ram[((seg * 16) + off) & 0xFFFFF]));
            Assert.True(audio.MidiPlaying);
            Assert.Contains(2, audio.ActiveMidiChannels);
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "MIDI" && e.Action == "PLAY" && e.MemoryRef == "5000:0100h" && e.ChannelsOrFormat.Contains("Ch 2"));

            audio.MidiStop();
            Assert.False(audio.MidiPlaying);
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "MIDI" && e.Action == "STOP");

            // Program 8237 DMA channel 1 + SB16 8-bit single-cycle transfer
            audio.OutPort(0x83, 0x02); // Page 2 -> 0x20000
            audio.OutPort(0x02, 0x00); audio.OutPort(0x02, 0x10); // Addr 0x1000 -> 0x21000
            audio.OutPort(0x22C, 0x40); audio.OutPort(0x22C, 165); // Time constant ~11025 Hz
            audio.OutPort(0x22C, 0x14); audio.OutPort(0x22C, 0xFF); audio.OutPort(0x22C, 0x00); // 256 bytes
            Assert.Equal(256, audio.PcmBytesPlayed);
            Assert.Equal(1, audio.PcmEventCount);
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "SFX" && e.Action == "DMA" && e.MemoryRef == "DMA1 @ 21000h");

            audio.Reset();
            Assert.Empty(audio.RecentAudioEvents);
            Assert.Empty(audio.ActiveMidiChannels);
        }

        [Fact]
        public void EmsImageTracking_Bload64KbWithHeader_Decodes320x200SpriteSheet()
        {
            // Verify 65,543-byte (65,536 payload + 7-byte 0xFD BSAVE header) sprite sheets decode cleanly as 320x200
            byte[] bsavedSheet = new byte[7 + 65536];
            bsavedSheet[0] = 0xFD;
            bsavedSheet[5] = 0x00; bsavedSheet[6] = 0x00; // 64 KB wrapped 16-bit BSAVE length
            for (int i = 0; i < 64000; i++) bsavedSheet[7 + i] = (byte)(i % 16);

            Assert.True(QBasicImageEncoder.TryDecodeSprite(bsavedSheet, 13, 8, false, out int w, out int h, out string fmt, out byte[] px));
            Assert.Equal(320, w);
            Assert.Equal(200, h);
            Assert.Contains("320×200", fmt);
            Assert.Equal(64000, px.Length);

            // Verify VirtualEms logical block read across 4x16KB pages
            var ems = new VirtualEms();
            int ax = 0x4300, bx = 8, dx = 0;
            ems.Int67(ref ax, ref bx, ref dx);
            int hdl = dx;
            for (int p = 0; p < 4; p++)
            {
                ax = 0x4400 | p; bx = p; dx = hdl;
                ems.Int67(ref ax, ref bx, ref dx);
            }
            var (mappedH, mappedLp) = ems.GetMappedPage(0);
            Assert.Equal(hdl, mappedH);
            Assert.Equal(0, mappedLp);
            ems.WriteBlock(0xD0000, bsavedSheet, 7, 65536);

            byte[] readBack = new byte[65536];
            Assert.True(ems.TryReadLogicalBlock(hdl, 0, readBack, 65536));
            Assert.Equal(bsavedSheet[7 + 1234], readBack[1234]);
        }

        [Fact]
        public void AudioTelemetry_TracksMidiAndSfxSourceLabels_AndClearsOnReset()
        {
            var audio = new VirtualAudioHardware();
            byte[] smf =
            {
                (byte)'M', (byte)'T', (byte)'h', (byte)'d',
                0, 0, 0, 6, 0, 0, 0, 1, 0, 96,
                (byte)'M', (byte)'T', (byte)'r', (byte)'k',
                0, 0, 0, 12,
                0x00, 0x90, 60, 100,
                0x60, 0x80, 60, 0,
                0x00, 0xFF, 0x2F, 0x00
            };
            audio.ReadPhysical = phys =>
            {
                int off = phys - 0x20000;
                return (off >= 0 && off < smf.Length) ? smf[off] : (byte)0;
            };
            audio.ResolveSourceLabel = phys => phys == 0x21000 ? "RESOURCE.BIN @ 12C2h" : null;

            audio.MidiSetSong(0x2000, 0x0000);
            audio.MidiPlay((seg, off) =>
            {
                int idx = PcMemoryMap.ToPhysicalAddress(seg, off) - 0x20000;
                return (idx >= 0 && idx < smf.Length) ? smf[idx] : (byte)0;
            }, "THEEND.MID");

            Assert.Equal("THEEND.MID", audio.LastMidiSource);
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "MIDI" && e.Action == "PLAY" && e.SourceLabel == "THEEND.MID");

            audio.MidiStop();
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "MIDI" && e.Action == "STOP" && e.SourceLabel == "THEEND.MID");

            // Trigger 8-bit DMA transfer from 0x21000 (resolved to RESOURCE.BIN @ 12C2h)
            audio.OutPort(0x83, 0x02);
            audio.OutPort(0x02, 0x00); audio.OutPort(0x02, 0x10);
            audio.OutPort(0x22C, 0x40); audio.OutPort(0x22C, 165);
            audio.OutPort(0x22C, 0x14); audio.OutPort(0x22C, 0x7F); audio.OutPort(0x22C, 0x00);

            Assert.Equal("RESOURCE.BIN @ 12C2h", audio.LastPcmSource);
            Assert.Contains(audio.RecentAudioEvents, e => e.Kind == "SFX" && e.Action == "DMA" && e.SourceLabel == "RESOURCE.BIN @ 12C2h");

            audio.Reset();
            Assert.Null(audio.LastMidiSource);
            Assert.Null(audio.LastPcmSource);
        }

        [Fact]
        public async Task SpriteSlicing_CallAbsolute6ByVal_TracksSegmentedSpriteWithSourceImageRef()
        {
            var host = new ScriptedTestHost();
            // Build a 64 KB Mode 13h sprite sheet (SPRITES.BIN) with a blank tile at (0,0) and colored tile at (32,16)
            byte[] sheet = new byte[64000];
            for (int r = 0; r < 16; r++)
            {
                for (int c = 0; c < 16; c++)
                {
                    sheet[(16 + r) * 320 + (32 + c)] = (byte)(1 + ((r + c) % 14));
                }
            }
            host.FileSystem.WriteFile("C:\\QBASIC\\SPRITES.BIN", sheet, "Image");

            string bas = """
            SCREEN 13
            DIM InRegs AS RegTypeX, OutRegs AS RegTypeX
            DIM Shape(256) AS INTEGER
            DIM Stub AS STRING
            Stub = CHR$(&HCA) + CHR$(&H0C) + CHR$(&H00)
            InRegs.ax = &H4300: InRegs.bx = 4
            CALL INTERRUPTX(&H67, InRegs, OutRegs)
            hdl% = OutRegs.dx
            FOR p% = 0 TO 3
              InRegs.ax = &H4400 + p%: InRegs.bx = p%: InRegs.dx = hdl%
              CALL INTERRUPTX(&H67, InRegs, OutRegs)
            NEXT p%
            DEF SEG = &HD000
            BLOAD "SPRITES.BIN", 0
            DEF SEG = VARSEG(Stub)
            CALL ABSOLUTE(BYVAL 0, BYVAL 0, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            CALL ABSOLUTE(BYVAL 32, BYVAL 16, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            DEF SEG
            END
            """;
            var prog = QBasicParser.Parse(bas, "SLICETEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var images = interp.CaptureTrackedImages();
            Assert.Contains(images, i => i.Method == "BLOAD" && i.FileName == "SPRITES.BIN");
            // Blank tile at (0,0) must be skipped
            Assert.DoesNotContain(images, i => i.Method == "SLICE" && i.SourceRegion == "16×16 @ (0, 0)");
            // Non-zero tile at (32,16) must be captured with SourceImageRef and valid thumbnail
            var slice = Assert.Single(images, i => i.Method == "SLICE");
            Assert.Equal("SPRITES.BIN", slice.SourceImageRef);
            Assert.Equal("16×16 @ (32, 16)", slice.SourceRegion);
            Assert.Equal(16, slice.Width);
            Assert.Equal(16, slice.Height);
            Assert.StartsWith("data:image/bmp;base64,", slice.ThumbnailDataUrl);
            Assert.Contains("SPRITES.BIN", slice.DetailSummary);
        }

        [Fact]
        public async Task SpriteSlicing_SortsBySourceImage_ThenTopToBottom_ThenLeftToRight()
        {
            var host = new ScriptedTestHost();
            byte[] sheetA = new byte[64000];
            byte[] sheetB = new byte[64000];
            void PaintTile(byte[] buf, int x, int y, byte c)
            {
                for (int r = 0; r < 16; r++)
                    for (int col = 0; col < 16; col++)
                        buf[(y + r) * 320 + (x + col)] = c;
            }
            PaintTile(sheetA, 48, 32, 3);
            PaintTile(sheetA, 16, 16, 4);
            PaintTile(sheetA, 48, 16, 5);
            PaintTile(sheetB, 0, 0, 6);
            host.FileSystem.WriteFile("C:\\QBASIC\\A_SHEET.BIN", sheetA, "Image");
            host.FileSystem.WriteFile("C:\\QBASIC\\B_SHEET.BIN", sheetB, "Image");

            string bas = """
            SCREEN 13
            DIM InRegs AS RegTypeX, OutRegs AS RegTypeX
            DIM Shape(256) AS INTEGER
            DIM Stub AS STRING
            Stub = CHR$(&HCA) + CHR$(&H0C) + CHR$(&H00)
            InRegs.ax = &H4300: InRegs.bx = 8
            CALL INTERRUPTX(&H67, InRegs, OutRegs)
            hdl% = OutRegs.dx
            FOR p% = 0 TO 3
              InRegs.ax = &H4400 + p%: InRegs.bx = p%: InRegs.dx = hdl%
              CALL INTERRUPTX(&H67, InRegs, OutRegs)
            NEXT p%
            DEF SEG = &HD000
            BLOAD "B_SHEET.BIN", 0
            DEF SEG = VARSEG(Stub)
            CALL ABSOLUTE(BYVAL 0, BYVAL 0, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            FOR p% = 0 TO 3
              InRegs.ax = &H4400 + p%: InRegs.bx = p% + 4: InRegs.dx = hdl%
              CALL INTERRUPTX(&H67, InRegs, OutRegs)
            NEXT p%
            DEF SEG = &HD000
            BLOAD "A_SHEET.BIN", 0
            DEF SEG = VARSEG(Stub)
            CALL ABSOLUTE(BYVAL 48, BYVAL 32, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            CALL ABSOLUTE(BYVAL 48, BYVAL 16, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            CALL ABSOLUTE(BYVAL 16, BYVAL 16, BYVAL &HD000, BYVAL 0, BYVAL VARSEG(Shape(0)), BYVAL VARPTR(Shape(0)), SADD(Stub))
            DEF SEG
            END
            """;
            var prog = QBasicParser.Parse(bas, "SLICESORT.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            var slices = interp.CaptureTrackedImages().Where(i => i.Method == "SLICE").ToList();
            Assert.Equal(4, slices.Count);
            Assert.Equal("A_SHEET.BIN", slices[0].SourceImageRef);
            Assert.Equal("16×16 @ (16, 16)", slices[0].SourceRegion);
            Assert.Equal("A_SHEET.BIN", slices[1].SourceImageRef);
            Assert.Equal("16×16 @ (48, 16)", slices[1].SourceRegion);
            Assert.Equal("A_SHEET.BIN", slices[2].SourceImageRef);
            Assert.Equal("16×16 @ (48, 32)", slices[2].SourceRegion);
            Assert.Equal("B_SHEET.BIN", slices[3].SourceImageRef);
            Assert.Equal("16×16 @ (0, 0)", slices[3].SourceRegion);
        }

        [Fact]
        public void Transpiler_EmitsValidCSharpForUdtDottedVarsMidAssignGetFileExitFunc()
        {
            string bas = """
            TYPE PlayerType
              Bonus AS STRING * 5
              Score AS INTEGER
            END TYPE
            TYPE BmpInfo
              Pal AS STRING * 16
            END TYPE
            DECLARE FUNCTION InitGame% ()
            COMMON SHARED MIDI.ERROR AS INTEGER
            DIM SHARED Player(1 TO 2) AS PlayerType
            DIM SHARED Credit(1 TO 2) AS STRING
            RESULT = InitGame
            END
            FUNCTION InitGame% ()
              DIM Bmp AS BmpInfo
              MIDI.ERROR = 1
              MID$(Bmp.Pal, 1, 1) = "A"
              MID$(Player(1).Bonus, 1, 1) = "B"
              MID$(Credit(1), 1, 1) = "C"
              OPEN "TEST.DAT" FOR BINARY AS #1
              GET #1, , MIDI.ERROR
              GET #1, , Player(1).Bonus
              GET #1, , Credit(1)
              GET #1, , Bmp
              CLOSE #1
              IF Player(1).Bonus = "BONUS" THEN
                InitGame% = 1
                EXIT FUNCTION
              END IF
              InitGame% = 0
            END FUNCTION
            """;
            var prog = QBasicParser.Parse(bas, "EXPORTSMOKE.BAS");
            var tr = QBasicToCSharpTranspiler.Transpile(prog);
            string cs = tr.CSharpCode;

            Assert.Contains("private double MIDI_ERROR = 0;", cs);
            Assert.DoesNotContain("MIDI.ERROR =", cs);
            Assert.DoesNotContain("ref MIDI.ERROR", cs);
            Assert.Contains("BMPINFO BMP = new BMPINFO();", cs);
            Assert.Contains("BMP.PAL = MID_ASSIGN(BMP.PAL,", cs);
            Assert.Contains("GET_ARRAY_FIELD_STR(\"PLAYER\", \"BONUS\",", cs);
            Assert.Contains("SET_ARRAY_FIELD(\"PLAYER\", \"BONUS\", MID_ASSIGN(", cs);
            Assert.Contains("SET_ARRAY(\"CREDIT\", MID_ASSIGN(GET_ARRAY_STR(\"CREDIT\", 1)", cs);
            Assert.Contains("GET_FILE(1, null, (object)BMP);", cs);
            Assert.Contains("return INITGAME_int;", cs);
            Assert.Contains("RESULT = INITGAME();", cs);
        }

        [Fact]
        public void ConsoleAppExporter_ExportPackageAsZip_BundlesAllZipProgramsSourcesAndRuntimeArtifacts()
        {
            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var arch = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                {
                    void AddText(string name, string text)
                    {
                        var e = arch.CreateEntry(name);
                        using var sw = new StreamWriter(e.Open());
                        sw.Write(text);
                    }
                    AddText("MYGAME.BAS", "PRINT \"GAME\"\r\nEND\r\n");
                    AddText("SETUP.BAS", "OPEN \"GAME.CFG\" FOR OUTPUT AS #1\r\nPRINT #1, \"OK\"\r\nCLOSE #1\r\n");
                    AddText("SHARED.BI", "' shared declarations\r\n");
                    var resEntry = arch.CreateEntry("ASSET.BIN");
                    using var rs = resEntry.Open();
                    rs.Write(new byte[] { 1, 2, 3, 4 });
                }
                zipBytes = ms.ToArray();
            }

            var vfs = new VirtualFileSystem();
            vfs.WriteTextFile("C:\\QBASIC\\GAME.CFG", "SFX=1\r\n", "Config");

            var pGame = QBasicParser.Parse("PRINT \"GAME\"\r\nEND\r\n", "MYGAME.BAS");
            var tGame = QBasicToCSharpTranspiler.Transpile(pGame);
            var pSetup = QBasicParser.Parse("PRINT \"SETUP\"\r\nEND\r\n", "SETUP.BAS");
            var tSetup = QBasicToCSharpTranspiler.Transpile(pSetup);

            byte[] out1 = ConsoleAppExporter.ExportPackageAsZip(
                "mygame.zip",
                new[] { new ExportedProgramUnit(pGame, tGame), new ExportedProgramUnit(pSetup, tSetup) },
                primaryProgram: null,
                sourceZipBytes: zipBytes,
                vfs: vfs);

            // Reversed input order must produce the exact same entry list and Program.cs launcher
            byte[] out2 = ConsoleAppExporter.ExportPackageAsZip(
                "mygame.zip",
                new[] { new ExportedProgramUnit(pSetup, tSetup), new ExportedProgramUnit(pGame, tGame) },
                primaryProgram: null,
                sourceZipBytes: zipBytes,
                vfs: vfs);

            using var z1 = new System.IO.Compression.ZipArchive(new MemoryStream(out1), System.IO.Compression.ZipArchiveMode.Read);
            using var z2 = new System.IO.Compression.ZipArchive(new MemoryStream(out2), System.IO.Compression.ZipArchiveMode.Read);
            var names1 = z1.Entries.Select(e => e.FullName).ToList();
            var names2 = z2.Entries.Select(e => e.FullName).ToList();
            Assert.Equal(names1, names2);

            Assert.Contains("mygame.csproj", names1);
            Assert.Contains("Program.cs", names1);
            Assert.Contains("MYGAME.cs", names1);
            Assert.Contains("SETUP.cs", names1);
            Assert.Contains("source/MYGAME.BAS", names1);
            Assert.Contains("source/SETUP.BAS", names1);
            Assert.Contains("source/SHARED.BI", names1);
            Assert.Contains("source/ASSET.BIN", names1);
            Assert.Contains("drives/C/QBASIC/ASSET.BIN", names1);
            Assert.Contains("drives/C/QBASIC/GAME.CFG", names1);

            using var pr = new StreamReader(z1.GetEntry("Program.cs")!.Open());
            string programCs = pr.ReadToEnd();
            Assert.Contains("[\"MYGAME.BAS\"] = () => new MYGAME(),", programCs);
            Assert.Contains("[\"SETUP.BAS\"] = () => new SETUP(),", programCs);
            Assert.Contains("throw new QBasicRunProgramException(target)", programCs);
            Assert.Contains("string nextTarget = args.Length > 0 ? args[0] : \"MYGAME\";", programCs);

            using var cr = new StreamReader(z1.GetEntry("mygame.csproj")!.Open());
            string csproj = cr.ReadToEnd();
            Assert.Contains("<EmbeddedResource Include=\"source\\MYGAME.BAS\" />", csproj);
            Assert.Contains("<EmbeddedResource Include=\"source\\SETUP.BAS\" />", csproj);
            Assert.Contains("<EmbeddedResource Include=\"source\\SHARED.BI\" />", csproj);
            Assert.Contains("<EmbeddedResource Include=\"source\\ASSET.BIN\" />", csproj);
        }

        [Fact]
        public async Task BloadTrackedImages_SupportsMoreThan64SimultaneousSprites()
        {
            var host = new ScriptedTestHost();
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("SCREEN 13");
            sb.AppendLine("DIM buf(200) AS INTEGER");
            sb.AppendLine("DEF SEG = VARSEG(buf(0))");

            for (int i = 0; i < 180; i++)
            {
                string fileName = $"T{i:D3}.SQR";
                byte[] tile = new byte[7 + 4 + 16 * 16];
                tile[0] = 0xFD; // BSAVE header
                tile[5] = (byte)((4 + 256) & 0xFF);
                tile[6] = (byte)(((4 + 256) >> 8) & 0xFF);
                tile[7] = 128; tile[8] = 0;   // 16 * 8 = 128 bits wide
                tile[9] = 16;  tile[10] = 0;  // 16 px high
                for (int p = 0; p < 256; p++)
                    tile[11 + p] = (byte)(1 + ((i + p) % 15));
                host.FileSystem.WriteFile($"C:\\QBASIC\\SQRS\\{fileName}", tile, "Image");
                sb.AppendLine($"BLOAD \"SQRS\\{fileName}\", 0");
            }
            sb.AppendLine("END");

            var prog = QBasicParser.Parse(sb.ToString(), "TYLPICKTEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var bloadImages = interp.CaptureTrackedImages().Where(i => i.Method == "BLOAD").ToList();
            Assert.Equal(180, bloadImages.Count);
            Assert.Contains(bloadImages, i => i.FileName.EndsWith("T000.SQR", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(bloadImages, i => i.FileName.EndsWith("T179.SQR", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task BloadTrackedImages_Supports1024AndSortsPutBeforeBload()
        {
            var host = new ScriptedTestHost();
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("SCREEN 13");
            sb.AppendLine("DIM buf(200) AS INTEGER");
            sb.AppendLine("DIM spr(200) AS INTEGER");
            sb.AppendLine("DEF SEG = VARSEG(buf(0))");

            for (int i = 0; i < 1023; i++)
            {
                string fileName = $"B{i:D4}.SQR";
                byte[] tile = new byte[7 + 4 + 4 * 4];
                tile[0] = 0xFD;
                tile[5] = (byte)(4 + 16);
                tile[7] = 32; // 4 * 8 bits
                tile[9] = 4;  // 4 px high
                for (int p = 0; p < 16; p++) tile[11 + p] = (byte)(1 + (i % 14));
                host.FileSystem.WriteFile($"C:\\QBASIC\\TILES\\{fileName}", tile, "Image");
                sb.AppendLine($"BLOAD \"TILES\\{fileName}\", 0");
            }
            // Add a PUT / DATA sprite AFTER BLOADs to verify PUT / DATA sorts before BLOAD
            sb.AppendLine("spr(0) = 32: spr(1) = 4");
            sb.AppendLine("FOR k% = 2 TO 10: spr(k%) = 14: NEXT k%");
            sb.AppendLine("PUT (0, 0), spr, PSET");
            sb.AppendLine("END");

            var prog = QBasicParser.Parse(sb.ToString(), "CAP1024.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var images = interp.CaptureTrackedImages();
            Assert.Equal(1024, images.Count);
            Assert.StartsWith("PUT", images[0].Method, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("BLOAD", images[1].Method);
            Assert.Equal(1023, images.Count(i => i.Method == "BLOAD"));
        }

        [Fact]
        public void Transpiler_HandlesInputUdt_ParamSuffix_CrossScopeGoto_UdtArrayArg_AndRunChainLauncher()
        {
            string bas = """
            TYPE HeroType
              cname AS STRING * 12
              hp AS INTEGER
            END TYPE
            TYPE BeeType
              x AS INTEGER
            END TYPE
            DIM SHARED Hero AS HeroType
            DIM SHARED Bees(1 TO 2) AS BeeType
            SELECT CASE x%
              CASE 1
                doneLbl:
                PRINT "OK"
            END SELECT
            GOTO doneLbl
            MoveBee Bees(1)
            CHAIN Drive$ + "NEXT.BAS"
            SUB ShowHero (l!, c$)
              LOCATE l, 1
              INPUT Hero.cname$
              INPUT Hero.hp
              PRINT c$
            END SUB
            SUB MoveBee (b AS BeeType)
              PRINT b.x
            END SUB
            """;
            var prog = QBasicParser.Parse(bas, "RPGTEST.BAS");
            var tr = QBasicToCSharpTranspiler.Transpile(prog);
            string cs = tr.CSharpCode;

            Assert.Contains("LOCATE(L_sng, 1);", cs);
            Assert.Contains("HERO.CNAME = INPUT_STR(", cs);
            Assert.Contains("HERO.HP = INPUT_NUM(", cs);
            Assert.Contains("MOVEBEE(GET_ARRAY_UDT<BEETYPE>(\"BEES\", 1));", cs);
            Assert.Contains("private string DRIVE_str = \"\";", cs);
            Assert.Contains("if (!(", cs); // Flattened control flow
            Assert.Contains("goto LBL_DONELBL;", cs);

            byte[] zip = ConsoleAppExporter.ExportPackageAsZip(
                "multi.zip",
                new[] { new ExportedProgramUnit(prog, tr) },
                primaryProgram: null,
                sourceZipBytes: null,
                vfs: null);
            using var z = new System.IO.Compression.ZipArchive(new MemoryStream(zip), System.IO.Compression.ZipArchiveMode.Read);
            using var sr = new StreamReader(z.GetEntry("Program.cs")!.Open());
            string programCs = sr.ReadToEnd();
            Assert.Contains("QBasicRunProgramException", programCs);
            Assert.Contains("while (!string.IsNullOrWhiteSpace(nextTarget))", programCs);
            Assert.Contains("app.CloseAllOpenFiles();", programCs);
        }

        [Fact]
        public async Task Wetspot2_RawIvtKeyboardHandler_UpdatesKbmatrixOnKeyPressAndRelease()
        {
            const string bas = """
            DIM SHARED kbcontrol(128) AS INTEGER, kbmatrix(128) AS INTEGER
            DIM SHARED readyFlag AS INTEGER, downRight AS INTEGER, upRight AS INTEGER, downEsc AS INTEGER
            RESTORE KeyboardRoutineData
            DEF SEG = VARSEG(kbcontrol(0))
            FOR i = 0 TO 153: READ q: POKE i, q: NEXT i
            n& = VARSEG(kbmatrix(0))
            POKE 16, (n& AND 255): POKE 17, ((n& AND &HFF00) \ 256)
            n& = VARPTR(kbmatrix(0))
            POKE 18, (n& AND 255): POKE 19, ((n& AND &HFF00) \ 256)
            DEF SEG
            DEF SEG = VARSEG(kbcontrol(0))
            CALL ABSOLUTE(0)
            DEF SEG
            readyFlag = 1
            DO
              IF kbmatrix(77) THEN downRight = 1
              IF downRight = 1 AND kbmatrix(77) = 0 THEN upRight = 1
              IF kbmatrix(1) THEN downEsc = 1: EXIT DO
            LOOP
            DEF SEG = VARSEG(kbcontrol(0))
            CALL ABSOLUTE(3)
            DEF SEG
            PRINT "OK:"; downRight; upRight; downEsc
            KeyboardRoutineData:
            DATA &HE9,&H1D,&H00,&HE9,&H3C,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00
            DATA &H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00,&H00
            DATA &H00,&H00,&H00,&H00,&H1E,&H31,&HC0,&H8E,&HD8,&HBE,&H24,&H00,&H0E,&H07
            DATA &HBF,&H14,&H00,&HFC,&HA5,&HA5,&H8C,&HC3,&H8E,&HC0,&HBF,&H24,&H00,&HB8
            DATA &H56,&H00,&HFA,&HAB,&H89,&HD8,&HAB,&HFB,&H1F,&HCB,&H1E,&H31,&HC0,&H8E
            DATA &HC0,&HBF,&H24,&H00,&HBE,&H14,&H00,&H0E,&H1F,&HFC,&HFA,&HA5,&HA5,&HFB
            DATA &H1F,&HCB,&HFB,&H9C,&H50,&H53,&H51,&H52,&H1E,&H56,&H06,&H57,&HE4,&H60
            DATA &HB4,&H01,&HA8,&H80,&H74,&H04,&HB4,&H00,&H24,&H7F,&HD0,&HE0,&H88,&HC3
            DATA &HB7,&H00,&HB0,&H00,&H2E,&H03,&H1E,&H12,&H00,&H2E,&H8E,&H1E,&H10,&H00
            DATA &H86,&HE0,&H89,&H07,&HE4,&H61,&H0C,&H82,&HE6,&H61,&H24,&H7F,&HE6,&H61
            DATA &HB0,&H20,&HE6,&H20,&H5F,&H07,&H5E,&H1F,&H5A,&H59,&H5B,&H58,&H9D,&HCF
            """;

            var host = new ScriptedTestHost();
            var program = QBasicParser.Parse(bas, "KBTEST.BAS");
            var interpreter = new QBasicInterpreter(program, host);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var runTask = interpreter.RunAsync(cts.Token);

            // Wait until the handler is installed and the loop is polling kbmatrix
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (DateTime.UtcNow < deadline && !host.Memory.HasRawIsr9)
                await Task.Delay(10);
            Assert.True(host.Memory.HasRawIsr9, "Raw INT 09h handler should be detected after CALL ABSOLUTE(0)");
            await Task.Delay(30);

            // Press and release Right Arrow (scancode 77), then press Escape (scancode 1) to exit loop
            host.Memory.SetKeyScanCode(77, true);
            await Task.Delay(50);
            host.Memory.SetKeyScanCode(77, false);
            await Task.Delay(50);
            host.Memory.SetKeyScanCode(1, true);
            await Task.Delay(50);
            host.Memory.SetKeyScanCode(1, false);

            await runTask;
            Assert.False(host.Memory.HasRawIsr9, "Raw INT 09h handler should be cleared after CALL ABSOLUTE(3)");
            Assert.Contains("OK: 1  1  1", host.Screen.SnapshotPlainText());
        }

        [Fact]
        public async Task Screen9_Palette_DecodesEga64ColorsAndScreen13UsesPackedVgaRgb()
        {
            const string bas = """
            SCREEN 9
            PALETTE 0, 1
            PALETTE 1, 46
            PALETTE 2, 44
            PALETTE 3, 54
            PALETTE 5, 7
            PALETTE 6, 4
            PALETTE 7, 3
            PALETTE 9, 63
            """;
            var host = new ScriptedTestHost();
            var program = QBasicParser.Parse(bas, "GORPAL.BAS");
            await new QBasicInterpreter(program, host).RunAsync(CancellationToken.None);

            Assert.Equal((0, 0, 170), host.Screen.GetPaletteColor(0));     // Blue sky
            Assert.Equal((255, 170, 85), host.Screen.GetPaletteColor(1));  // Gorillas
            Assert.Equal((255, 0, 85), host.Screen.GetPaletteColor(2));    // Explosion / wind arrow (0b101100)
            Assert.Equal((255, 255, 0), host.Screen.GetPaletteColor(3));   // Sun (0b110110)
            Assert.Equal((170, 170, 170), host.Screen.GetPaletteColor(5)); // Gray building
            Assert.Equal((170, 0, 0), host.Screen.GetPaletteColor(6));     // Red building
            Assert.Equal((0, 170, 170), host.Screen.GetPaletteColor(7));   // Cyan building
            Assert.Equal((255, 255, 255), host.Screen.GetPaletteColor(9)); // White

            // Verify SCREEN 13 still decodes 18-bit packed VGA RGB (R + G*256 + B*65536)
            host.Screen.SetScreenMode(13);
            host.Screen.SetQBasicPaletteEntry(1, 63 + (32 * 256) + (16 * 65536));
            Assert.Equal((252, 128, 64), host.Screen.GetPaletteColor(1));
        }

        [Fact]
        public async Task Screen9_CircleAspectArcsPaint_AndCls2ViewportClear()
        {
            const string bas = """
            SCREEN 9
            pi# = 4 * ATN(1#)
            ' Draw pixel above VIEW PRINT 9 TO 24 (row 2)
            PSET (10, 20), 15
            ' Draw a yellow sun with aspect ratio + PAINT containment + bottom smile arc
            CIRCLE (320, 25), 12, 3
            PAINT (320, 25), 3
            CIRCLE (320, 25), 8, 0, (210 * pi# / 180), (330 * pi# / 180)
            ' Draw a wrap-around right-side arc (7*pi/4 -> pi/4) at (100, 180)
            CIRCLE (100, 180), 9, 1, 7 * pi# / 4, pi# / 4
            """;
            var host = new ScriptedTestHost();
            var program = QBasicParser.Parse(bas, "CIRCTEST.BAS");
            await new QBasicInterpreter(program, host).RunAsync(CancellationToken.None);

            // Aspect ratio: SCREEN 9 (640x350) -> ry ≈ 12 * 35/48 = 8.75 -> top of sun is at y=16, NOT y=13
            Assert.Equal(3, host.Screen.GetPixelColor(320, 16));
            Assert.Equal(0, host.Screen.GetPixelColor(320, 13));
            // PAINT stayed inside the sun (sky at 300,25 stays 0)
            Assert.Equal(0, host.Screen.GetPixelColor(300, 25));
            Assert.Equal(3, host.Screen.GetPixelColor(320, 25));
            // Smile arc (210..330 deg) drew ONLY below center (y > 25), NOT above (y < 25)
            Assert.Equal(0, host.Screen.GetPixelColor(320, 31));
            Assert.Equal(3, host.Screen.GetPixelColor(320, 19));
            // Wrap-around right arc (7*pi/4..pi/4) drew right side (x=109,y=180), NOT left side (x=91,y=180)
            Assert.Equal(1, host.Screen.GetPixelColor(109, 180));
            Assert.Equal(0, host.Screen.GetPixelColor(91, 180));

            // CLS 2 with VIEW PRINT 9 TO 24 clears pixels in rows 9..24 (y=112..335) and keeps row 2 (y=20)
            host.Screen.SetViewPrint(9, 24);
            host.Screen.Cls(2);
            Assert.Equal(15, host.Screen.GetPixelColor(10, 20));
            Assert.Equal(0, host.Screen.GetPixelColor(109, 180));
        }

        [Fact]
        public async Task LabelHelp_ProvidesTargetLineLink_AndUnderscoreContinuesStatement()
        {
            const string bas = """
            MONDEF = 42
            EXPTS = 7
            GOTO ENDMENU
            PRINT "SKIPPED"
            ENDMENU:
            GOOMBA
            PRINT MONDEF; EXPTS
            END
            SUB GOOMBA
            SHARED A, B, C, EXPTS _
            , MONDEF
            MONDEF = MONDEF + EXPTS
            END SUB
            """;

            var program = QBasicParser.Parse(bas, "LBLCONT.BAS");
            Assert.Equal(5, program.FindLabelLine("ENDMENU", fromLine: 3, out string scopeDesc));
            Assert.Equal("in main program", scopeDesc);

            // Verify help catalog recognizes GOTO target label and includes clickable "line 5" reference
            var gotoLineTokens = QBasicLexer.TokenizeLine("GOTO ENDMENU", lineNumber: 3);
            var labelTok = gotoLineTokens.First(t => t.UpperText == "ENDMENU");
            var help = QBasicHelpCatalog.DescribeToken(labelTok, program);
            Assert.NotNull(help);
            Assert.Equal("Label: ENDMENU", help.Term);
            Assert.Contains("line 5", help.Summary);
            Assert.Contains("line 5", help.RuntimeHint);

            // Verify trailing '_' in comment, string, or identifier name does NOT trigger continuation
            var safeTokens = QBasicLexer.Tokenize("foo_ = 1\n' comment _\nPRINT \"hi _\"\nPRINT 2");
            Assert.Contains(safeTokens, t => t.Kind == QBasicTokenKind.Identifier && t.Text == "foo_");
            Assert.Equal(4, safeTokens.Count(t => t.Kind == QBasicTokenKind.NewLine));

            // Verify SUB GOOMBA SHARED continuation actually shares MONDEF at runtime (42 + 7 = 49)
            var host = new ScriptedTestHost();
            await new QBasicInterpreter(program, host).RunAsync(CancellationToken.None);
            Assert.Contains("49  7", host.Screen.SnapshotPlainText());
        }

        [Fact]
        public void VirtualDosShell_MsDos5Commands_Redirection_AndSimulatedQbasic()
        {
            var fs = new VirtualFileSystem();
            var screen = new VirtualScreenBuffer();
            var logs = new List<string>();
            var shell = new VirtualDosShell();

            fs.SetWorkingLocation('C', "\\QBASIC");
            fs.WriteTextFile("C:\\QBASIC\\ALPHA.BAS", "PRINT 1");
            fs.WriteTextFile("C:\\QBASIC\\BETA.BAS", "PRINT 2");
            fs.WriteTextFile("C:\\QBASIC\\TEMP1.TMP", "x");
            fs.WriteTextFile("C:\\QBASIC\\TEMP2.TMP", "y");

            // ECHO, >, >>, and >NUL
            shell.Execute("echo off", fs, screen, logs.Add);
            Assert.False(shell.EchoEnabled);
            shell.Execute("echo Line 1 > log.txt", fs, screen, logs.Add);
            shell.Execute("echo Line 2 >> log.txt", fs, screen, logs.Add);
            shell.Execute("echo Should vanish >NUL", fs, screen, logs.Add);
            Assert.False(fs.TryGetFile("C:\\QBASIC\\NUL", out _));
            Assert.True(fs.TryGetFile("C:\\QBASIC\\LOG.TXT", out var logFile));
            Assert.Equal("Line 1\r\nLine 2\r\n", System.Text.Encoding.UTF8.GetString(logFile.Content));

            // MKDIR, CD, CD ..
            shell.Execute("mkdir SUBDIR", fs, screen, logs.Add);
            Assert.True(fs.DirectoryExists("C:\\QBASIC\\SUBDIR"));
            shell.Execute("cd SUBDIR", fs, screen, logs.Add);
            Assert.Equal("\\QBASIC\\SUBDIR", fs.CurrentDirectory);
            shell.Execute("cd ..", fs, screen, logs.Add);
            Assert.Equal("\\QBASIC", fs.CurrentDirectory);

            // COPY with wildcard into subdir
            shell.Execute("copy *.bas SUBDIR\\", fs, screen, logs.Add);
            Assert.True(fs.TryGetFile("C:\\QBASIC\\SUBDIR\\ALPHA.BAS", out _));
            Assert.True(fs.TryGetFile("C:\\QBASIC\\SUBDIR\\BETA.BAS", out _));

            // ERASE / DEL with wildcard
            shell.Execute("erase *.tmp", fs, screen, logs.Add);
            Assert.False(fs.TryGetFile("C:\\QBASIC\\TEMP1.TMP", out _));
            Assert.False(fs.TryGetFile("C:\\QBASIC\\TEMP2.TMP", out _));

            // All requested MS-DOS 5 DIR flag combinations
            string RunDir(string cmd)
            {
                shell.Execute(cmd + " > dirout.txt", fs, screen, logs.Add);
                Assert.True(fs.TryGetFile("C:\\QBASIC\\DIROUT.TXT", out var outFile));
                return System.Text.Encoding.UTF8.GetString(outFile.Content);
            }

            string dirsOnly = RunDir("dir/b/a:d");
            Assert.Equal("SUBDIR\r\n", dirsOnly);

            string filesOnly = RunDir("dir /a-d/on/b");
            Assert.Contains("ALPHA.BAS", filesOnly);
            Assert.Contains("BETA.BAS", filesOnly);
            Assert.DoesNotContain("SUBDIR", filesOnly);

            string allBare = RunDir("dir/a/on/b");
            Assert.Contains("ALPHA.BAS", allBare);
            Assert.Contains("SUBDIR", allBare);

            string allBareWide = RunDir("dir/a/on/w/b");
            Assert.Contains("ALPHA.BAS", allBareWide);
            Assert.Contains("SUBDIR", allBareWide);

            string plainBare = RunDir("dir/b");
            Assert.Contains("ALPHA.BAS", plainBare);

            string barePaged = RunDir("dir /b/on/p");
            Assert.Contains("BETA.BAS", barePaged);

            // Simulated QBASIC / QB /RUN invocation
            shell.Execute("qbasic /run *.bas > qb.log", fs, screen, logs.Add);
            Assert.True(fs.TryGetFile("C:\\QBASIC\\QB.LOG", out var qbLog));
            string qbText = System.Text.Encoding.UTF8.GetString(qbLog.Content);
            Assert.Contains("ALPHA.BAS", qbText);
            Assert.Contains("BETA.BAS", qbText);
            Assert.Contains("/RUN", qbText);

            shell.Execute("qb /run alpha.bas >NUL", fs, screen, logs.Add);
            Assert.Contains(logs, l => l.Contains("[Simulated QB]") && l.Contains("ALPHA.BAS"));
        }

        [Fact]
        public void LabelHelp_ReferenceCounts_ZeroOneAndMoreThanFive()
        {
            const string bas = """
            GOTO ONCE
            GOTO MANY
            GOTO MANY
            GOTO MANY
            GOTO MANY
            GOTO MANY
            GOTO MANY
            GOTO MANY
            UNUSED:
            ONCE:
            MANY:
            END
            """;

            var program = QBasicParser.Parse(bas, "LBLREFS.BAS");

            var unusedHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("UNUSED:", 9).First(t => t.UpperText == "UNUSED"),
                program);
            Assert.Contains("Referenced 0 times.", unusedHelp.Summary);
            Assert.Equal("Not referenced anywhere", unusedHelp.RuntimeHint);

            // Clicking the definition line itself MUST show the usage site even when referenced once (Issue #3)
            var onceDefHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("ONCE:", 10).First(t => t.UpperText == "ONCE"),
                program);
            Assert.Contains("Referenced 1 time: line 1.", onceDefHelp.Summary);
            Assert.Equal("Used at line 1", onceDefHelp.RuntimeHint);

            // Clicking a reference line jumps to definition and keeps count omitted for a single ref
            var onceRefHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("GOTO ONCE", 1).First(t => t.UpperText == "ONCE"),
                program);
            Assert.DoesNotContain("Referenced", onceRefHelp.Summary);
            Assert.Equal("Jump to line 10", onceRefHelp.RuntimeHint);

            var manyHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("MANY:", 11).First(t => t.UpperText == "MANY"),
                program);
            Assert.Contains("Referenced 7 times: line 2, line 3, line 4, line 5, line 6 (+2 more).", manyHelp.Summary);
        }

        [Fact]
        public async Task ZipImport_PreservesFolderStructureWithoutRootFiles()
        {
            using var zipStream = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                // Intentionally NO files at the root of the zip
                zip.CreateEntry("MYGAME/EMPTY/");
                var mainEntry = zip.CreateEntry("MYGAME/SRC/MAIN.BAS");
                using (var w = new StreamWriter(mainEntry.Open()))
                    w.Write("PRINT \"HI\"\r\n");
                var dataEntry = zip.CreateEntry("MYGAME/DATA/MAP.DAT");
                using (var w = new BinaryWriter(dataEntry.Open()))
                    w.Write(new byte[] { 1, 2, 3, 4 });
            }

            var fs = new VirtualFileSystem();
            fs.SetWorkingLocation('C', "\\QBASIC");

            var result = await BasPackageImporter.ImportAsync(
                new[] { new RawUploadedFile { FileName = "mygame.zip", Bytes = zipStream.ToArray() } },
                fs);

            Assert.Single(result.ImportedPrograms);
            Assert.True(fs.TryGetFile("C:\\QBASIC\\MYGAME\\SRC\\MAIN.BAS", out _));
            Assert.True(fs.TryGetFile("C:\\QBASIC\\MYGAME\\DATA\\MAP.DAT", out _));
            Assert.True(fs.DirectoryExists("C:\\QBASIC\\MYGAME\\EMPTY"));
            Assert.Contains("C:\\QBASIC\\MYGAME\\SRC\\MAIN.BAS", result.MountedAssetPaths);
            Assert.Contains("C:\\QBASIC\\MYGAME\\DATA\\MAP.DAT", result.MountedAssetPaths);
        }

        [Fact]
        public void ProcedureHelp_CallCounts_ZeroOneAndMoreThanFive()
        {
            const string bas = """
            UnusedSub
            OnceSub
            CALL ManySub
            CALL ManySub
            x% = ManyFn% + ManyFn%
            CALL ManySub
            ManySub
            ManySub
            ManySub
            ManySub
            END
            SUB RealUnused
            END SUB
            SUB OnceSub
            END SUB
            SUB ManySub
            END SUB
            FUNCTION ManyFn%
              ManyFn% = 1
            END FUNCTION
            """;

            var program = QBasicParser.Parse(bas, "PROCREFS.BAS");

            var unusedHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("SUB RealUnused", 12).First(t => t.UpperText == "REALUNUSED"),
                program);
            Assert.Contains("Called 0 times.", unusedHelp.Summary);
            Assert.Equal("Not called anywhere", unusedHelp.RuntimeHint);

            // Clicking the SUB definition line MUST show its call site even when called once (Issue #3)
            var onceDefHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("SUB OnceSub", 14).First(t => t.UpperText == "ONCESUB"),
                program);
            Assert.Contains("Called 1 time: line 2.", onceDefHelp.Summary);
            Assert.Equal("Called at line 2", onceDefHelp.RuntimeHint);

            // Clicking a call site jumps to the SUB definition and keeps count omitted for a single call
            var onceCallHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("OnceSub", 2).First(t => t.UpperText == "ONCESUB"),
                program);
            Assert.DoesNotContain("Called ", onceCallHelp.Summary);
            Assert.Equal("Jump to line 14", onceCallHelp.RuntimeHint);

            var manyHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("SUB ManySub", 16).First(t => t.UpperText == "MANYSUB"),
                program);
            Assert.Contains("Called 7 times: line 3, line 4, line 6, line 7, line 8 (+2 more).", manyHelp.Summary);

            // FUNCTION self-return assignment on line 19 must NOT count as a call
            var fnHelp = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("FUNCTION ManyFn%", 18).First(t => t.UpperText == "MANYF%N" || t.UpperText == "MANYFN%"),
                program);
            Assert.Contains("Called 2 times: line 5, line 5.", fnHelp.Summary);
        }

        [Fact]
        public void VirtualDosShell_Interactive_HelpSwitchesTypePipeMoreAndCls()
        {
            var fs = new VirtualFileSystem();
            var screen = new VirtualScreenBuffer(80, 25);
            var shell = new VirtualDosShell();
            fs.SetWorkingLocation('C', "\\QBASIC");

            var longLines = string.Join("\r\n", Enumerable.Range(1, 30).Select(i => $"LINE {i:00}: HELLO DOS 5"));
            fs.WriteTextFile("C:\\QBASIC\\LONG.TXT", longLines + "\r\n", "Data");

            // HELP lists commands
            var helpAll = shell.ExecuteInteractive("HELP", fs, screen);
            Assert.Contains("DIR", helpAll.OutputText);
            Assert.Contains("TYPE", helpAll.OutputText);
            Assert.Contains("MORE", helpAll.OutputText);
            Assert.Contains("MKDIR", helpAll.OutputText);

            var helpDir = shell.ExecuteInteractive("HELP DIR", fs, screen);
            Assert.Contains("/B", helpDir.OutputText);
            Assert.Contains("/W", helpDir.OutputText);

            // Every supported command responds to /?
            foreach (var cmd in VirtualDosShell.SupportedCommands)
            {
                var h = shell.ExecuteInteractive($"{cmd.Name} /?", fs, screen);
                Assert.False(string.IsNullOrWhiteSpace(h.OutputText), $"Expected /? help for {cmd.Name}");
                Assert.DoesNotContain("Bad command", h.OutputText);
            }

            // TYPE existing & missing
            var typeOk = shell.ExecuteInteractive("TYPE LONG.TXT", fs, screen);
            Assert.Contains("LINE 01: HELLO DOS 5", typeOk.OutputText);
            Assert.Contains("LINE 30: HELLO DOS 5", typeOk.OutputText);

            var typeMiss = shell.ExecuteInteractive("TYPE MISSING.TXT", fs, screen);
            Assert.Contains("File not found", typeMiss.OutputText, StringComparison.OrdinalIgnoreCase);

            // | MORE sets RequiresMorePaging
            var paged = shell.ExecuteInteractive("TYPE LONG.TXT | MORE", fs, screen);
            Assert.True(paged.RequiresMorePaging);
            Assert.Contains("LINE 01: HELLO DOS 5", paged.OutputText);

            var dirPaged = shell.ExecuteInteractive("DIR /B | MORE", fs, screen);
            Assert.True(dirPaged.RequiresMorePaging);
            Assert.Contains("LONG.TXT", dirPaged.OutputText);

            // CLS returns ClearScreen
            var clsRes = shell.ExecuteInteractive("CLS", fs, screen);
            Assert.True(clsRes.ClearScreen);

            // Mutations reflect immediately in VirtualFileSystem
            shell.ExecuteInteractive("MKDIR DOCS", fs, screen);
            Assert.True(fs.DirectoryExists("C:\\QBASIC\\DOCS"));
            shell.ExecuteInteractive("ECHO HELLO>DOCS\\HI.TXT", fs, screen);
            Assert.True(fs.TryGetFile("C:\\QBASIC\\DOCS\\HI.TXT", out var hi));
            Assert.Contains("HELLO", System.Text.Encoding.UTF8.GetString(hi.Content));
            shell.ExecuteInteractive("COPY DOCS\\HI.TXT DOCS\\HI2.TXT", fs, screen);
            Assert.True(fs.TryGetFile("C:\\QBASIC\\DOCS\\HI2.TXT", out _));
            shell.ExecuteInteractive("DEL DOCS\\HI.TXT", fs, screen);
            Assert.False(fs.TryGetFile("C:\\QBASIC\\DOCS\\HI.TXT", out _));
        }

        [Fact]
        public async Task VariableAssignment_StringAndIntegerSigils_DoNotCollide()
        {
            // Case 1: default typing — a$ = gif$ with FOR a% loop
            const string basDefault = """
            gif$ = "SPRITE.GIF"
            FOR a% = 1 TO 3
              a$ = gif$
            NEXT a%
            PRINT "DEFAULT:"; a$; ":"; a%
            """;
            var h1 = new ScriptedTestHost();
            var i1 = new QBasicInterpreter(QBasicParser.Parse(basDefault, "SIGIL1.BAS"), h1);
            await i1.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, i1.Status);
            Assert.Contains("DEFAULT:SPRITE.GIF: 4", h1.Screen.SnapshotPlainText());

            // Case 2: DEFINT A-Z + DIM a AS STRING with FOR a% loop
            const string basDefInt = """
            DEFINT A-Z
            DIM a AS STRING
            gif$ = "HERO.GIF"
            FOR a% = 1 TO 5
              a$ = gif$
            NEXT a%
            PRINT "DEFINT:"; a$; ":"; a%
            """;
            var h2 = new ScriptedTestHost();
            var i2 = new QBasicInterpreter(QBasicParser.Parse(basDefInt, "SIGIL2.BAS"), h2);
            await i2.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, i2.Status);
            Assert.Contains("DEFINT:HERO.GIF: 6", h2.Screen.SnapshotPlainText());

            // Case 3: DEFSTR A-Z + DIM a AS INTEGER with a$ = gif$
            const string basDefStr = """
            DEFSTR A-Z
            DIM a AS INTEGER
            gif$ = "BG.GIF"
            FOR a% = 1 TO 2
              a$ = gif$
            NEXT a%
            PRINT "DEFSTR:"; a$; ":"; a%
            """;
            var h3 = new ScriptedTestHost();
            var i3 = new QBasicInterpreter(QBasicParser.Parse(basDefStr, "SIGIL3.BAS"), h3);
            await i3.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, i3.Status);
            Assert.Contains("DEFSTR:BG.GIF: 3", h3.Screen.SnapshotPlainText());

            // Case 4: zero-arg numeric FUNCTION GIF must NOT intercept string variable gif$
            const string basProcCollision = """
            gif$ = "TILE.GIF"
            a$ = gif$
            PRINT "PROC:"; a$; ":"; GIF
            FUNCTION GIF
              GIF = 99
            END FUNCTION
            """;
            var h4 = new ScriptedTestHost();
            var i4 = new QBasicInterpreter(QBasicParser.Parse(basProcCollision, "SIGIL4.BAS"), h4);
            await i4.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, i4.Status);
            Assert.Contains("PROC:TILE.GIF: 99", h4.Screen.SnapshotPlainText());

            // Case 5: global fixed-length DIM a$ AS STRING * 2 must NOT truncate local a$ inside a SUB
            const string basLocalScope = """
            DIM a$ AS STRING * 2
            a$ = "ZZ"
            TestSub
            PRINT "GLOBAL:"; a$
            SUB TestSub
              gif$ = "LONGNAME.GIF"
              a$ = gif$
              PRINT "LOCAL:"; a$
            END SUB
            """;
            var h5 = new ScriptedTestHost();
            var i5 = new QBasicInterpreter(QBasicParser.Parse(basLocalScope, "SIGIL5.BAS"), h5);
            await i5.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, i5.Status);
            string s5 = h5.Screen.SnapshotPlainText();
            Assert.Contains("LOCAL:LONGNAME.GIF", s5);
            Assert.Contains("GLOBAL:ZZ", s5);
        }

        [Fact]
        public async Task PerProcedureDefInt_BeforeLaterDefSng_DecodesGifHeaderAndClosesHandle1()
        {
            // Minimal valid 2x2 2-color GIF87a (color 0 = black, color 1 = bright red 252,0,0)
            byte[] gif =
            {
                (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7', (byte)'a',
                0x02, 0x00, 0x02, 0x00, 0x80, 0x00, 0x00,
                0x00, 0x00, 0x00, 0xFC, 0x00, 0x00,
                0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00,
                0x02, 0x03, 0x0C, 0x10, 0x05, 0x00, 0x3B
            };

            const string bas = """
            SCREEN 13
            drawGif "TINY.GIF"
            savePalette "OUT"
            LOCATE 10, 1
            PRINT "OK"
            END

            SUB drawGif (gif$)
            DEFINT A-Z
            DIM Prefix(4095), Suffix(4095), OutStack(4095), shiftout%(8)
            DIM Ybase AS LONG, powersof2(11) AS LONG, WorkCode AS LONG
            FOR a% = 0 TO 7: shiftout%(8 - a%) = 2 ^ a%: NEXT a%
            FOR a% = 0 TO 11: powersof2(a%) = 2 ^ a%: NEXT a%
            a$ = gif$
            OPEN a$ FOR BINARY AS #1
            a$ = "      ": GET #1, , a$
            GET #1, , TotalX: GET #1, , TotalY: GOSUB GetByte
            NumColors = 2 ^ ((a% AND 7) + 1): NoPalette = (a% AND 128) = 0
            GOSUB GetByte: Background = a%
            GOSUB GetByte: IF a% <> 0 THEN PRINT "Bad screen descriptor.": GOTO subEnd
            IF NoPalette = 0 THEN p$ = SPACE$(NumColors * 3): GET #1, , p$
            DO
                GOSUB GetByte
                IF a% = 44 THEN
                    EXIT DO
                ELSEIF a% <> 33 THEN
                    PRINT "Unknown extension type.": GOTO subEnd
                END IF
                GOSUB GetByte
                DO: GOSUB GetByte: a$ = SPACE$(a%): GET #1, , a$: LOOP UNTIL a% = 0
            LOOP
            GET #1, , XStart: GET #1, , YStart: GET #1, , XLength: GET #1, , YLength
            XEnd = XStart + XLength: YEnd = YStart + YLength: GOSUB GetByte
            Interlaced = a% AND 64: PassNumber = 0: PassStep = 8
            GOSUB GetByte
            ClearCode = 2 ^ a%
            EOSCode = ClearCode + 1
            FirstCode = ClearCode + 2: NextCode = FirstCode
            StartCodeSize = a% + 1: CodeSize = StartCodeSize
            StartMaxCode = 2 ^ (a% + 1) - 1: MaxCode = StartMaxCode
            BitsIn = 0: BlockSize = 0: BlockPointer = 1
            x% = XStart: y% = YStart: Ybase = y% * 320&
            DEF SEG = &HA000
            IF NoPalette = 0 THEN
                OUT &H3C7, 0: OUT &H3C8, 0
                FOR a% = 1 TO NumColors * 3: OUT &H3C9, ASC(MID$(p$, a%, 1)) \ 4: NEXT a%
            END IF
            LINE (0, 0)-(319, 199), Background, BF
            DO
                GOSUB GetCode
                IF Code <> EOSCode THEN
                    IF Code = ClearCode THEN
                        NextCode = FirstCode
                        CodeSize = StartCodeSize
                        MaxCode = StartMaxCode
                        GOSUB GetCode
                        CurCode = Code: LastCode = Code: LastPixel = Code
                        IF x% < 320 THEN POKE x% + Ybase, LastPixel
                        x% = x% + 1: IF x% = XEnd THEN GOSUB NextScanLine
                    ELSE
                        CurCode = Code: StackPointer = 0
                        IF Code > NextCode THEN EXIT DO
                        IF Code = NextCode THEN
                            CurCode = LastCode
                            OutStack(StackPointer) = LastPixel
                            StackPointer = StackPointer + 1
                        END IF
                        DO WHILE CurCode >= FirstCode
                            OutStack(StackPointer) = Suffix(CurCode)
                            StackPointer = StackPointer + 1
                            CurCode = Prefix(CurCode)
                        LOOP
                        LastPixel = CurCode
                        IF x% < 320 THEN POKE x% + Ybase, LastPixel
                        x% = x% + 1: IF x% = XEnd THEN GOSUB NextScanLine
                        FOR a% = StackPointer - 1 TO 0 STEP -1
                            IF x% < 320 THEN POKE x% + Ybase, OutStack(a%)
                            x% = x% + 1: IF x% = XEnd THEN GOSUB NextScanLine
                        NEXT a%
                        IF NextCode < 4096 THEN
                            Prefix(NextCode) = LastCode
                            Suffix(NextCode) = LastPixel
                            NextCode = NextCode + 1
                            IF NextCode > MaxCode AND CodeSize < 12 THEN
                                CodeSize = CodeSize + 1
                                MaxCode = MaxCode * 2 + 1
                            END IF
                        END IF
                        LastCode = Code
                    END IF
                END IF
            LOOP UNTIL DoneFlag OR Code = EOSCode
            CLOSE #1
            EXIT SUB
            GetByte: a$ = " ": GET #1, , a$: a% = ASC(a$): RETURN
            NextScanLine:
                y% = y% + 1
                x% = XStart: Ybase = y% * 320&: DoneFlag = y% > 199
            RETURN
            GetCode:
                IF BitsIn = 0 THEN GOSUB ReadBufferedByte: LastChar = a%: BitsIn = 8
                WorkCode = LastChar \ shiftout%(BitsIn)
                DO WHILE CodeSize > BitsIn
                    GOSUB ReadBufferedByte: LastChar = a%
                    WorkCode = WorkCode OR LastChar * powersof2(BitsIn)
                    BitsIn = BitsIn + 8
                LOOP
                BitsIn = BitsIn - CodeSize
                Code = WorkCode AND MaxCode
            RETURN
            ReadBufferedByte:
                IF BlockPointer > BlockSize THEN
                    GOSUB GetByte: BlockSize = a%
                    a$ = SPACE$(BlockSize): GET #1, , a$
                    BlockPointer = 1
                END IF
                a% = ASC(MID$(a$, BlockPointer, 1)): BlockPointer = BlockPointer + 1
            RETURN
            subEnd:
            END SUB

            DEFSNG A-Z
            SUB savePalette (file$)
            OPEN file$ + ".pal" FOR OUTPUT AS #1
            PRINT #1, "DONE"
            CLOSE #1
            END SUB
            """;

            var host = new ScriptedTestHost();
            host.FileSystem.WriteFile("C:\\QBASIC\\TINY.GIF", gif, "Data");
            var prog = QBasicParser.Parse(bas, "GIFTEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string screen = host.Screen.SnapshotPlainText();
            Assert.DoesNotContain("Unknown extension type", screen);
            Assert.DoesNotContain("Bad screen descriptor", screen);
            Assert.Contains("OK", screen);
            Assert.Equal(1, host.Screen.GetPixelColor(0, 0));
            Assert.Equal(0, host.Screen.GetPixelColor(1, 0));
            Assert.Equal(0, host.Screen.GetPixelColor(0, 1));
            Assert.Equal(1, host.Screen.GetPixelColor(1, 1));
            Assert.Equal((byte)252, host.Screen.GetPaletteColor(1).R);
            Assert.True(host.FileSystem.TryGetFile("C:\\QBASIC\\OUT.PAL", out _));
        }

        [Fact]
        public async Task Mode13Bsave63999_ProducesBloadAndBsaveThumbnails()
        {
            const string bas = """
            SCREEN 13
            LINE (0, 0)-(31, 31), 14, BF
            DEF SEG = &HA000
            BSAVE "FRAME.SSH", 0, 63999
            BLOAD "FRAME.SSH", 0
            DEF SEG
            END
            """;
            var host = new ScriptedTestHost();
            var prog = QBasicParser.Parse(bas, "QBVSSH.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            var images = interp.CaptureTrackedImages();
            var bsave = Assert.Single(images, i => i.Method == "BSAVE" && i.FileName == "FRAME.SSH");
            var bload = Assert.Single(images, i => i.Method == "BLOAD" && i.FileName == "FRAME.SSH");
            Assert.Equal(320, bsave.Width);
            Assert.Equal(200, bsave.Height);
            Assert.StartsWith("data:image/bmp;base64,", bsave.ThumbnailDataUrl);
            Assert.Equal(320, bload.Width);
            Assert.Equal(200, bload.Height);
            Assert.StartsWith("data:image/bmp;base64,", bload.ThumbnailDataUrl);

            // Raw headerless 63,999-byte payload also decodes as 320x200
            var raw63999 = new byte[63999];
            raw63999[0] = 12;
            raw63999[63998] = 9;
            Assert.True(QBasicImageEncoder.TryDecodeSprite(raw63999, 13, 8, false, out int w, out int h, out _, out byte[] px));
            Assert.Equal(320, w);
            Assert.Equal(200, h);
            Assert.Equal((byte)12, px[0]);
            Assert.Equal((byte)9, px[63998]);
            Assert.Equal((byte)0, px[63999]);
        }

        [Fact]
        public void VirtualFileSystem_VersionIncrementsOnMutations()
        {
            var fs = new VirtualFileSystem();
            long v0 = fs.Version;
            fs.CreateDirectory("C:\\QBASIC\\THQ");
            long v1 = fs.Version;
            Assert.True(v1 > v0);

            fs.WriteFile("C:\\QBASIC\\THQ\\A.DAT", new byte[100], "Data");
            long v2 = fs.Version;
            Assert.True(v2 > v1);

            fs.WriteFile("C:\\QBASIC\\THQ\\A.DAT", new byte[2500], "Data");
            long v3 = fs.Version;
            Assert.True(v3 > v2);

            fs.MoveFile("C:\\QBASIC\\THQ\\A.DAT", 'D', "\\MOVED");
            long v4 = fs.Version;
            Assert.True(v4 > v3);

            fs.DeleteFile("D:\\MOVED\\A.DAT");
            long v5 = fs.Version;
            Assert.True(v5 > v4);
        }

        [Fact]
        public async Task DrawMacroLanguage_AndVarPtrStr_RendersBlueEntAndCommands()
        {
            const string bas = """
            SCREEN 13
            LINE (0, 0)-(319, 199), 15, BF
            PSET (160, 100), 15
            BLUENT$ = "A3C0G10D15F5NU25D20L10NE10R13D3R2U3NL2R2D3NL2U3R2U20NG3E2H2NH3U22H4BD20P1,0BL9P1,0BD27P1,0C0BR8BD5P1,0BR2P1,0"
            DRAW "BD20BR70": DRAW "X" + VARPTR$(BLUENT$)

            ' Verify absolute move, scale, color, B/N prefixes, and P fill on a closed box
            DRAW "A0S8C4BM20,20R10D10L10U10BF2,2P2,4"

            ' Verify X + VARPTR$ on a string array element
            DIM M$(1)
            M$(1) = "C12R8"
            DRAW "BM10,180": DRAW "X" + VARPTR$(M$(1))

            ' Verify descriptor length is 3 bytes with tag 0x03
            d$ = VARPTR$(BLUENT$)
            PRINT "LEN="; LEN(d$); "TAG="; ASC(LEFT$(d$, 1))
            END
            """;

            var host = new ScriptedTestHost();
            var prog = QBasicParser.Parse(bas, "DRAWTEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            Assert.Contains("LEN= 3", host.Screen.SnapshotPlainText());
            Assert.Contains("TAG= 3", host.Screen.SnapshotPlainText());

            // Verify S8 (2x scale) red-bordered green-filled 20x20 square at (20,20)-(40,40)
            Assert.Equal(4, host.Screen.GetPixelColor(20, 20));
            Assert.Equal(4, host.Screen.GetPixelColor(40, 40));
            Assert.Equal(2, host.Screen.GetPixelColor(30, 30));

            // Verify string array DRAW "X" + VARPTR$(M$(1)) drew bright red line at (10,180)-(18,180)
            Assert.Equal(12, host.Screen.GetPixelColor(10, 180));
            Assert.Equal(12, host.Screen.GetPixelColor(18, 180));

            // Verify BLUENT$ drew both color-0 outline and color-1 painted interior near (230, 120)
            int outlinePixels = 0;
            int blueFillPixels = 0;
            for (int y = 70; y < 180; y++)
            {
                for (int x = 160; x < 310; x++)
                {
                    int c = host.Screen.GetPixelColor(x, y);
                    if (c == 0) outlinePixels++;
                    else if (c == 1) blueFillPixels++;
                }
            }
            Assert.True(outlinePixels > 50, $"Expected >50 outline (color 0) pixels from BLUENT$, got {outlinePixels}");
            Assert.True(blueFillPixels > 100, $"Expected >100 blue fill (color 1) pixels from BLUENT$, got {blueFillPixels}");
            // Ensure flood fill did not leak across the whole 320x200 screen
            Assert.Equal(15, host.Screen.GetPixelColor(315, 195));
            Assert.Equal(15, host.Screen.GetPixelColor(5, 5));
        }

        [Fact]
        public async Task BlueNova_DrawPaintCursorAndScreenReset_MatchesReference()
        {
            const string bas = """
            DECLARE SUB CENTER1 (L!, C$)
            DECLARE SUB MAINMENU ()
            DECLARE SUB BACKGROUND ()
            SCREEN 7, , , 1
            CLS
            PAINT (1, 1), 11
            BLUENT$ = "A3C0G10D15F5NU25D20L10NE10R13D3R2U3NL2R2D3NL2U3R2U20NG3E2H2NH3U22H4BD20P1,0BL9P1,0BD27P1,0C0BR8BD5P1,0BR2P1,0"
            DRAW "BD20BR70": DRAW "X" + VARPTR$(BLUENT$)
            DIM BLUENT2%(1 TO 1000)
            DIM CLEARSH%(1 TO 1000)
            GET (6, 9)-(71, 26), BLUENT2%
            GET (75, 9)-(140, 26), CLEARSH%
            CLS
            SCREEN 7, , , 0
            BACKGROUND
            PUT (125, 50), BLUENT2%, PSET
            DIM TITLEPIC%(1 TO 2000)
            GET (115, 45)-(200, 120), TITLEPIC%
            END

            SUB BACKGROUND
            PAINT (1, 1), 11
            CIRCLE (150, 100), 30, 14
            PAINT (150, 100), 14
            LINE (0, 100)-(400, 100), 10
            PAINT (1, 150), 10
            DRAW "U50L1"
            DRAW "C8E20F20E20F20E20F20E20F20E20F20E20F20E20F20E20F20"
            LINE (0, 100)-(400, 100), 8
            X = 4: PAINT (X, 99), 8
            FOR B = 1 TO 8
            X = X + 43
            PAINT (X, 99), 8
            NEXT
            END SUB

            SUB CENTER1 (L!, C$)
                LOCATE L!, 20 - LEN(C$) / 2: PRINT C$
            END SUB

            SUB MAINMENU
            CENTER1 15, "BEGIN MISSION"
            CENTER1 17, "INSTRUCTIONS"
            CENTER1 19, " HIGH SCORES"
            CENTER1 21, "EXIT"
            CENTER1 23, "(PRESS 'S' TO MAKE SELECTION.)"
            END SUB
            """;

            var host = new ScriptedTestHost();
            var prog = QBasicParser.Parse(bas, "BLUENOVA.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);

            // Sky at top MUST be cyan (11), NOT flooded grey (8)
            Assert.Equal(11, host.Screen.GetPixelColor(10, 10));
            Assert.Equal(11, host.Screen.GetPixelColor(160, 20));
            Assert.Equal(11, host.Screen.GetPixelColor(300, 20));
            // Ground MUST be green (10)
            Assert.Equal(10, host.Screen.GetPixelColor(10, 150));
            Assert.Equal(10, host.Screen.GetPixelColor(200, 180));
            // Mountains MUST be filled grey (8) inside their peaks
            Assert.Equal(8, host.Screen.GetPixelColor(20, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(60, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(100, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(140, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(180, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(220, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(260, 90));
            Assert.Equal(8, host.Screen.GetPixelColor(300, 90));
            // Yellow sun MUST appear above the mountains around (150, 75)
            Assert.Equal(14, host.Screen.GetPixelColor(150, 75));
            // Blue ship MUST be visible in the sky around (125..190, 50..67)
            int blueShipPx = 0;
            for (int y = 50; y <= 67; y++)
                for (int x = 125; x <= 190; x++)
                    if (host.Screen.GetPixelColor(x, y) == 1) blueShipPx++;
            Assert.True(blueShipPx > 100, $"Expected >100 blue (1) ship pixels in PUT(125,50), got {blueShipPx}");

            // Now run TITLESCREEN sequence and verify red ship cursor lands next to BEGIN MISSION (~x=60..82, y=104..132), NOT at x=300!
            string titleBas = bas.Replace("END\n\nSUB BACKGROUND", """
            CLS
            COLOR 0, 0
            PUT (110, 20), TITLEPIC%, PSET
            COLOR 1
            CENTER1 1, "THE HUNT FOR BLUE NOVA"
            MAINMENU
            TITLESEL$ = "A2C4NE8F8U4NL4U2R2U2NL2U2L2ND6U2NL4U3BL2BD8NL3U2L3D2BL3"
            DRAW "BD94BL30"
            DRAW "X" + VARPTR$(TITLESEL$)
            END

            SUB BACKGROUND
            """);
            var host2 = new ScriptedTestHost();
            var interp2 = new QBasicInterpreter(QBasicParser.Parse(titleBas, "BLUENOVA_TITLE.BAS"), host2);
            await interp2.RunAsync(CancellationToken.None);
            Assert.Equal(ExecutionStatus.Completed, interp2.Status);

            int redInMenuSlot = 0;
            int redOnFarRight = 0;
            for (int y = 0; y < 200; y++)
            {
                for (int x = 0; x < 320; x++)
                {
                    if (host2.Screen.GetPixelColor(x, y) == 4)
                    {
                        if (x >= 55 && x <= 90 && y >= 100 && y <= 135) redInMenuSlot++;
                        if (x >= 240) redOnFarRight++;
                    }
                }
            }
            Assert.True(redInMenuSlot > 15, $"Expected red cursor ship pixels near BEGIN MISSION (x=55..90, y=100..135), got {redInMenuSlot}");
            Assert.Equal(0, redOnFarRight);
        }

        [Fact]
        public async Task ExitBox_Screen7_WrapsWholeLinesToColumn1AndPreservesAlignment()
        {
            const string bas = """
            SCREEN 7
            CLS
            COLOR 4
            LOCATE 5, 21
            PRINT "ÉÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍ»"
            LOCATE 6, 21
            PRINT "º    ***COPYRIGHT SDM INC., 1995***  º"
            LOCATE 17, 21
            PRINT "ÈÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍÍ¼"
            COLOR 1
            LOCATE 22, 30
            PRINT "PRESS 'C' TO CONTINUE."
            END
            """;

            var host = new ScriptedTestHost();
            var prog = QBasicParser.Parse(bas, "EXITBOX_TEST.BAS");
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);

            var cells = host.Screen.SnapshotCells();
            // 38-char lines starting at col 21 on 40-col screen must wrap intact to col 1 of the NEXT row
            Assert.Equal(' ', cells[4, 20].Character); // row 5 stays blank
            Assert.Equal('É', cells[5, 0].Character);  // row 6 col 1
            Assert.Equal('»', cells[5, 37].Character); // row 6 col 38
            Assert.Equal('º', cells[6, 0].Character);  // row 7 col 1
            Assert.Equal('È', cells[17, 0].Character); // row 18 col 1
            Assert.Equal('¼', cells[17, 37].Character);// row 18 col 38

            // 22-char line at row 22 col 30 wraps intact to row 23 col 1
            Assert.Equal(' ', cells[21, 29].Character);
            string row23 = new string(Enumerable.Range(0, 22).Select(c => cells[22, c].Character).ToArray());
            Assert.Equal("PRESS 'C' TO CONTINUE.", row23);
        }

        [Fact]
        public async Task BlueNova_DrawA3AspectRatio_ClosesWithoutLeak()
        {
            const string bas = """
            SCREEN 7
            CLS
            PAINT (1, 1), 11
            BLUENT$ = "A3C0G10D15F5NU25D20L10NE10R13D3R2U3NL2R2D3NL2U3R2U20NG3E2H2NH3U22H4BD20P1,0BL9P1,0BD27P1,0C0BR8BD5P1,0BR2P1,0"
            DRAW "BD20BR70": DRAW "X" + VARPTR$(BLUENT$)
            DIM BLUENT2%(1 TO 1000)
            GET (6, 9)-(71, 26), BLUENT2%
            CLS
            LINE (0, 0)-(319, 199), 11, BF
            PUT (125, 50), BLUENT2%, PSET
            END
            """;

            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(QBasicParser.Parse(bas, "BLUENOVA_ASPECT.BAS"), host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            // Sky corners of the PUT box must remain pure cyan (11) — zero blue flood leak
            Assert.Equal(11, host.Screen.GetPixelColor(125, 50));
            Assert.Equal(11, host.Screen.GetPixelColor(190, 50));
            Assert.Equal(11, host.Screen.GetPixelColor(190, 67));

            int minX = 999, maxX = -1, minY = 999, maxY = -1, blueCount = 0;
            for (int y = 45; y <= 72; y++)
            {
                for (int x = 120; x <= 195; x++)
                {
                    if (host.Screen.GetPixelColor(x, y) == 1)
                    {
                        blueCount++;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            int w = maxX - minX + 1;
            int h = maxY - minY + 1;
            Assert.True(w >= 60 && w <= 66, $"Expected aspect-corrected ship width 60..66 px, got {w}");
            Assert.True(h >= 14 && h <= 18, $"Expected aspect-corrected ship height 14..18 px, got {h}");
            Assert.True(blueCount >= 350 && blueCount <= 600, $"Expected closed interior blue fill (~446 px), got {blueCount}");
        }

        [Fact]
        public async Task OnErrorHandledException_LogsErrorToHost()
        {
            const string bas = """
            ON ERROR GOTO ErrHandler
            OPEN "NO_SUCH_FILE_XYZ.DAT" FOR INPUT AS #1
            END
            ErrHandler:
            RESUME NEXT
            """;

            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(QBasicParser.Parse(bas, "ONERR_LOG.BAS"), host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Contains(host.Logs, l => l.Contains("ERROR", StringComparison.Ordinal) && l.Contains("code 53", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task WindowScreen_3DBox_CentersCubeAndSupportsCartesianAndReset()
        {
            // Issue #2: 3DBOX.BAS uses WINDOW SCREEN (-320, -200)-(320, 200) in SCREEN 13
            const string bas = """
            DECLARE SUB INITIALIZE ()
            DECLARE SUB POINTINTERP ()
            DECLARE SUB DRAWBOX ()
            CLS
            SCREEN 13
            TYPE PNT
                X1 AS INTEGER: X2 AS INTEGER: X3 AS INTEGER: X4 AS INTEGER
                X5 AS INTEGER: X6 AS INTEGER: X7 AS INTEGER: X8 AS INTEGER
                Y1 AS INTEGER: Y2 AS INTEGER: Y3 AS INTEGER: Y4 AS INTEGER
                Y5 AS INTEGER: Y6 AS INTEGER: Y7 AS INTEGER: Y8 AS INTEGER
                Z1 AS INTEGER: Z2 AS INTEGER: Z3 AS INTEGER: Z4 AS INTEGER
                Z5 AS INTEGER: Z6 AS INTEGER: Z7 AS INTEGER: Z8 AS INTEGER
            END TYPE
            TYPE SPNT
                X1 AS INTEGER: X2 AS INTEGER: X3 AS INTEGER: X4 AS INTEGER
                X5 AS INTEGER: X6 AS INTEGER: X7 AS INTEGER: X8 AS INTEGER
                Y1 AS INTEGER: Y2 AS INTEGER: Y3 AS INTEGER: Y4 AS INTEGER
                Y5 AS INTEGER: Y6 AS INTEGER: Y7 AS INTEGER: Y8 AS INTEGER
            END TYPE
            DIM SHARED PNT AS PNT
            DIM SHARED SPNT AS SPNT
            WINDOW SCREEN (-320, -200)-(320, 200)
            INITIALIZE
            POINTINTERP
            DRAWBOX
            END

            SUB DRAWBOX
            SHARED SPNT AS SPNT
            LINE (SPNT.X8, SPNT.Y8)-(SPNT.X2, SPNT.Y2), 15
            LINE (SPNT.X1, SPNT.Y1)-(SPNT.X4, SPNT.Y4), 15
            LINE (SPNT.X1, SPNT.Y1)-(SPNT.X5, SPNT.Y5), 15
            LINE (SPNT.X3, SPNT.Y3)-(SPNT.X2, SPNT.Y2), 15
            LINE (SPNT.X3, SPNT.Y3)-(SPNT.X5, SPNT.Y5), 15
            LINE (SPNT.X3, SPNT.Y3)-(SPNT.X7, SPNT.Y7), 15
            LINE (SPNT.X6, SPNT.Y6)-(SPNT.X2, SPNT.Y2), 15
            LINE (SPNT.X6, SPNT.Y6)-(SPNT.X4, SPNT.Y4), 15
            LINE (SPNT.X6, SPNT.Y6)-(SPNT.X7, SPNT.Y7), 15
            LINE (SPNT.X8, SPNT.Y8)-(SPNT.X4, SPNT.Y4), 15
            LINE (SPNT.X8, SPNT.Y8)-(SPNT.X5, SPNT.Y5), 15
            LINE (SPNT.X1, SPNT.Y1)-(SPNT.X7, SPNT.Y7), 15
            END SUB

            SUB INITIALIZE
            SHARED PNT AS PNT
            PNT.X1 = -20: PNT.Y1 = 20: PNT.Z1 = 20
            PNT.X2 = -20: PNT.Y2 = 20: PNT.Z2 = -20
            PNT.X3 = 20: PNT.Y3 = 20: PNT.Z3 = -20
            PNT.X4 = 20: PNT.Y4 = 20: PNT.Z4 = 20
            PNT.X5 = -20: PNT.Y5 = -20: PNT.Z5 = 20
            PNT.X6 = -20: PNT.Y6 = -20: PNT.Z6 = -20
            PNT.X7 = 20: PNT.Y7 = -20: PNT.Z7 = -20
            PNT.X8 = 20: PNT.Y8 = -20: PNT.Z8 = 20
            END SUB

            SUB POINTINTERP
            SHARED SPNT AS SPNT, PNT AS PNT
            SPNT.X1 = PNT.X1 / PNT.Z1 * 20: SPNT.Y1 = PNT.Y1 / PNT.Z1 * 20
            SPNT.X2 = PNT.X2 / PNT.Z2 * 20: SPNT.Y2 = PNT.Y2 / PNT.Z2 * 20
            SPNT.X3 = PNT.X3 / PNT.Z3 * 20: SPNT.Y3 = PNT.Y3 / PNT.Z3 * 20
            SPNT.X4 = PNT.X4 / PNT.Z4 * 20: SPNT.Y4 = PNT.Y4 / PNT.Z4 * 20
            SPNT.X5 = PNT.X5 / PNT.Z5 * 20: SPNT.Y5 = PNT.Y5 / PNT.Z5 * 20
            SPNT.X6 = PNT.X6 / PNT.Z6 * 20: SPNT.Y6 = PNT.Y6 / PNT.Z6 * 20
            SPNT.X7 = PNT.X7 / PNT.Z7 * 20: SPNT.Y7 = PNT.Y7 / PNT.Z7 * 20
            SPNT.X8 = PNT.X8 / PNT.Z8 * 20: SPNT.Y8 = PNT.Y8 / PNT.Z8 * 20
            END SUB
            """;

            var host = new ScriptedTestHost();
            var interp = new QBasicInterpreter(QBasicParser.Parse(bas, "3DBOX.BAS"), host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            Assert.True(host.Screen.HasLogicalWindow);

            // Top-left corner MUST remain blank (cube must NOT draw at origin 0,0)
            int topLeftLit = 0;
            for (int y = 0; y <= 30; y++)
                for (int x = 0; x <= 30; x++)
                    if (host.Screen.GetPixelColor(x, y) == 15) topLeftLit++;
            Assert.Equal(0, topLeftLit);

            // Cube corners (±20, ±20) map near center (150..170, 90..110)
            int centerLit = 0;
            for (int y = 85; y <= 115; y++)
                for (int x = 145; x <= 175; x++)
                    if (host.Screen.GetPixelColor(x, y) == 15) centerLit++;
            Assert.True(centerLit >= 40, $"Expected centered 3D cube wireframe pixels around (160,100), got {centerLit}");

            // Cartesian WINDOW (Y increases upward), WINDOW reset, and STEP
            const string cartBas = """
            SCREEN 13
            CLS
            WINDOW (-10, -10)-(10, 10)
            PSET (0, 10), 12
            PSET (0, -10), 10
            PSET (-10, 0), 14
            PSET STEP(20, 0), 11
            WINDOW
            PSET (5, 5), 9
            END
            """;
            var host2 = new ScriptedTestHost();
            var interp2 = new QBasicInterpreter(QBasicParser.Parse(cartBas, "WIN_CART.BAS"), host2);
            await interp2.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp2.Status);
            Assert.False(host2.Screen.HasLogicalWindow);
            Assert.Equal(12, host2.Screen.GetPixelColor(160, 0));   // Y=+10 => top row
            Assert.Equal(10, host2.Screen.GetPixelColor(160, 199)); // Y=-10 => bottom row
            Assert.Equal(14, host2.Screen.GetPixelColor(0, 100));   // X=-10 => left edge
            Assert.Equal(11, host2.Screen.GetPixelColor(319, 100)); // STEP(+20,0) => right edge
            Assert.Equal(9, host2.Screen.GetPixelColor(5, 5));      // After WINDOW reset => raw pixel (5,5)
        }

        [Fact]
        public async Task Sketch2_ChainedOnErrorAndDriveProbing_DetectsMissingFilesAndSetsErr53()
        {
            // Issue #3: SKETCH2.BAS chains ON ERROR GOTO handlers across drives A:, B:, C:\, D:
            const string bas = """
            BEGIN:
              ON ERROR GOTO FIX12
            DD$ = "A"
            OPEN DD$ + ":POINTER" FOR INPUT AS #1
            CLOSE #1
            GOTO FOUND
            FIX12:
              ON ERROR GOTO FIX22
            DD$ = "B"
            OPEN DD$ + ":POINTER" FOR INPUT AS #1
            CLOSE #1
            GOTO FOUND
            FIX22:
              ON ERROR GOTO FIX32
            DD$ = "C:\"
            OPEN DD$ + "POINTER" FOR INPUT AS #1
            CLOSE #1
            GOTO FOUND
            FIX32:
              ON ERROR GOTO BIGOOPS2
            DD$ = "D"
            OPEN DD$ + ":POINTER" FOR INPUT AS #1
            CLOSE #1
            GOTO FOUND
            BIGOOPS2:
            IF ERR = 53 THEN
                PRINT "NO DATA FILES!"
            END IF
            PRINT "ERR="; ERR
            END
            FOUND:
            PRINT "FOUND:"; DD$
            END
            """;

            // Case 1: POINTER exists in C:\QBASIC\POINTER, NOT on A:, B:, C:\, or D:
            // Must NOT match C:\QBASIC\POINTER via loose fallback when explicit drives/roots are probed!
            var hostMissing = new ScriptedTestHost();
            hostMissing.FileSystem.SetWorkingLocation('C', "\\QBASIC");
            hostMissing.FileSystem.WriteTextFile("C:\\QBASIC\\POINTER", "dummy");

            var prog = QBasicParser.Parse(bas, "SKETCH2_PROBE.BAS");
            var interpMissing = new QBasicInterpreter(prog, hostMissing);
            await interpMissing.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interpMissing.Status);
            Assert.Null(interpMissing.ErrorMessage);
            string missingScreen = hostMissing.Screen.SnapshotPlainText();
            Assert.Contains("NO DATA FILES!", missingScreen);
            Assert.Contains("ERR= 53", missingScreen);

            // Case 2: POINTER exists at C:\POINTER (missing on A: and B:) -> chains FIX12 -> FIX22 -> FOUND:C:\
            var hostFound = new ScriptedTestHost();
            hostFound.FileSystem.SetWorkingLocation('C', "\\QBASIC");
            hostFound.FileSystem.WriteTextFile("C:\\POINTER", "found!");

            var interpFound = new QBasicInterpreter(prog, hostFound);
            await interpFound.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interpFound.Status);
            Assert.Null(interpFound.ErrorMessage);
            Assert.Contains("FOUND:C:\\", hostFound.Screen.SnapshotPlainText());

            // Also verify FIX12: definition line shows its 1 ON ERROR GOTO reference site
            var fix12Help = QBasicHelpCatalog.DescribeToken(
                QBasicLexer.TokenizeLine("FIX12:", 7).First(t => t.UpperText == "FIX12"),
                prog);
            Assert.Contains("Referenced 1 time: line 2.", fix12Help.Summary);
            Assert.Equal("Used at line 2", fix12Help.RuntimeHint);
        }

        [Fact]
        public void ParseGetAndPut_OptionalHash_DisambiguatesFileAndGraphics()
        {
            const string bas = @"
GET 1, 29, BYTE
GET #1, 31, BYTE
GET (1), 19, byte2
GET (10, 20)-(30, 40), sprite
GET STEP (0, 0)-(15, 15), sprite2
PUT 1, 1, BYTE
PUT #1, 2, BYTE
PUT (10, 20), sprite, PSET
PUT STEP (5, 5), sprite2, XOR
";
            var prog = QBasicParser.Parse(bas);
            Assert.Equal(9, prog.MainStatements.Count);
            Assert.IsType<GetFileStmt>(prog.MainStatements[0]);
            Assert.IsType<GetFileStmt>(prog.MainStatements[1]);
            Assert.IsType<GetFileStmt>(prog.MainStatements[2]);
            Assert.IsType<GetGraphicsStmt>(prog.MainStatements[3]);
            Assert.IsType<GetGraphicsStmt>(prog.MainStatements[4]);
            Assert.IsType<PutFileStmt>(prog.MainStatements[5]);
            Assert.IsType<PutFileStmt>(prog.MainStatements[6]);
            Assert.IsType<PutGraphicsStmt>(prog.MainStatements[7]);
            Assert.IsType<PutGraphicsStmt>(prog.MainStatements[8]);
        }

        [Fact]
        public async Task BinaryGetPut_WithoutHash_ReadsBmpHeaderAndPixels()
        {
            // Minimal valid 8-bit uncompressed 100x50 BMP matching FRONT.BMP header offsets (data starts at 1078, 1-based 1079)
            byte[] bmp = new byte[1078 + 50 * 100];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(1078).CopyTo(bmp, 10);
            BitConverter.GetBytes(40).CopyTo(bmp, 14);
            BitConverter.GetBytes(100).CopyTo(bmp, 18);
            BitConverter.GetBytes(50).CopyTo(bmp, 22);
            BitConverter.GetBytes((short)1).CopyTo(bmp, 26);
            BitConverter.GetBytes((short)8).CopyTo(bmp, 28);   // byte 29 (1-based) = 8 bpp
            BitConverter.GetBytes(0).CopyTo(bmp, 30);          // byte 31 (1-based) = 0 (uncompressed)
            // First palette entry (BGR at offset 54 / 1-based 55): bright cyan
            bmp[54] = 255; bmp[55] = 200; bmp[56] = 10;
            // First pixel of bottom row (1-based 1079) = color index 3
            bmp[1078] = 3;
            // Second pixel = color index 1
            bmp[1079] = 1;

            var host = new ScriptedTestHost();
            host.FileSystem.SetWorkingLocation('C', "\\QBASIC");
            host.FileSystem.WriteFile("C:\\QBASIC\\FRONT.BMP", bmp, "Data");

            const string bas = @"
SCREEN 13
DIM BYTE AS STRING * 1
DIM byte2 AS STRING * 2
DIM rgb AS STRING * 3
DIM biggo AS STRING * 320
OPEN ""FRONT.BMP"" FOR BINARY AS 1
GET 1, 29, BYTE
IF ASC(BYTE) <> 8 THEN PRINT ""Not an 8 bit image"": END
GET 1, 31, BYTE
IF ASC(BYTE) > 0 THEN PRINT ""This is a compressed BMP"": END
GET 1, 19, byte2
xsize = CVI(byte2)
GET 1, 23, byte2
ysize = CVI(byte2)
GET #1, 55, rgb
GET 1, 1079, biggo
p0 = ASC(MID$(biggo, 1, 1))
p1 = ASC(MID$(biggo, 2, 1))
CLOSE 1
OPEN ""OUT.BIN"" FOR BINARY AS 2
BYTE = CHR$(66)
PUT 2, 1, BYTE
BYTE = "" ""
GET 2, 1, BYTE
outb = ASC(BYTE)
CLOSE 2
PRINT ""OK:"" + LTRIM$(STR$(xsize)) + ""x"" + LTRIM$(STR$(ysize)) + "" P="" + LTRIM$(STR$(p0)) + "","" + LTRIM$(STR$(p1)) + "" RGB="" + LTRIM$(STR$(ASC(MID$(rgb, 3, 1)))) + "" OUT="" + LTRIM$(STR$(outb))
";
            var prog = QBasicParser.Parse(bas);
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            string screen = host.Screen.SnapshotPlainText();
            Assert.DoesNotContain("Not an 8 bit image", screen);
            Assert.DoesNotContain("compressed BMP", screen);
            Assert.Contains("OK:100x50 P=3,1 RGB=10 OUT=66", screen);
        }

        [Fact]
        public async Task MarblesPipeline_BloadFallbackAndBufferPut_DrawsMarblePixels()
        {
            // Build a BSAVE-formatted Marbles.PIC (7-byte header + 8 marbles * 62 INTEGERs = 992 bytes)
            byte[] payload = new byte[992];
            for (int m = 0; m < 8; m++)
            {
                int baseOff = m * 124;
                // 4-byte GET header: 12px * 8bpp = 96 bits, 10px high
                payload[baseOff + 0] = 96;
                payload[baseOff + 1] = 0;
                payload[baseOff + 2] = 10;
                payload[baseOff + 3] = 0;
                byte color = (byte)(15 - m); // distinct non-zero color per marble
                for (int i = 0; i < 120; i++)
                    payload[baseOff + 4 + i] = color;
            }
            byte[] pic = new byte[7 + payload.Length];
            pic[0] = 0xFD;
            BitConverter.GetBytes((ushort)payload.Length).CopyTo(pic, 5);
            System.Buffer.BlockCopy(payload, 0, pic, 7, payload.Length);

            var host = new ScriptedTestHost();
            host.FileSystem.SetWorkingLocation('C', "\\QBASIC");
            // Uploaded directly to C:\QBASIC\ (NOT the hardcoded C:\Matt\QB\Projects\Marbles\ path)
            host.FileSystem.WriteFile("C:\\QBASIC\\MARBLES.PIC", pic, "Data");

            const string bas = @"
DEFINT A-Z
CONST bEpi = 62
CONST White = 0, Red = 1
Size& = (999 - 7) \ 2
DIM SHARED Marble(Size&)
DEF SEG = VARSEG(Marble(0))
    BLOAD ""C:\Matt\QB\Projects\Marbles\Marbles.PIC"", 0
DEF SEG
SCREEN 13
REDIM Buffer(32001)
Buffer(0) = 2560
Buffer(1) = 187
Buffset& = VARPTR(Buffer(2))
w.Offset& = VARPTR(Marble(White * bEpi)) + 4
r.Offset& = VARPTR(Marble(Red * bEpi)) + 4
w.X = 10: w.Y = 20
r.X = 50: r.Y = 60
FOR x = 0 TO 11
    FOR y = 0 TO 9
        DEF SEG = VARSEG(Marble(0))
        w.Colr = PEEK((y * 12) + w.Offset& + x)
        r.Colr = PEEK((y * 12) + r.Offset& + x)
        DEF SEG = VARSEG(Buffer(0))
        IF w.Colr > 0 THEN
            POKE ((y + w.Y) * 320&) + Buffset& + (w.X + x), w.Colr
            POKE ((y + r.Y) * 320&) + Buffset& + (r.X + x), r.Colr
        END IF
        DEF SEG
    NEXT
NEXT
PUT (0, 0), Buffer, PSET
ERASE Buffer
END
";
            var prog = QBasicParser.Parse(bas);
            var interp = new QBasicInterpreter(prog, host);
            await interp.RunAsync(CancellationToken.None);

            Assert.Equal(ExecutionStatus.Completed, interp.Status);
            Assert.Null(interp.ErrorMessage);
            Assert.Equal(15, host.Screen.GetVisualPixelColor(15, 25)); // White marble
            Assert.Equal(14, host.Screen.GetVisualPixelColor(55, 65)); // Red marble
            Assert.Equal(0, host.Screen.GetVisualPixelColor(0, 0));    // Background
        }

        [Fact]
        public void ImageEncoder_PrefersGetHeaderOverRawPageFor64KbBuffer()
        {
            byte[] buf = new byte[64004];
            // 2560 (320 * 8) width, 187 height
            buf[0] = 0x00; buf[1] = 0x0A;
            buf[2] = 0xBB; buf[3] = 0x00;
            buf[4] = 15; // first pixel

            bool ok = QBasicImageEncoder.TryDecodeSprite(buf, 13, 8, false, out int w, out int h, out string fmt, out byte[] px);
            Assert.True(ok);
            Assert.Equal(320, w);
            Assert.Equal(187, h);
            Assert.Contains("8bpp", fmt);
            Assert.Equal(15, px[0]);

            // Genuine raw 64,000-byte VGA Mode 13h page still decodes as 320x200
            byte[] rawPage = new byte[64000];
            rawPage[0] = 9;
            Assert.True(QBasicImageEncoder.TryDecodeSprite(rawPage, 13, 8, false, out int rw, out int rh, out _, out byte[] rpx));
            Assert.Equal(320, rw);
            Assert.Equal(200, rh);
            Assert.Equal(9, rpx[0]);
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
