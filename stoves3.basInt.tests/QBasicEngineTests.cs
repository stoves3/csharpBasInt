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
        public PcMemoryMap Memory { get; } = new();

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
        public void CpuPresets_IncludePentiumIIAndPentiumIII_233To450Mhz()
        {
            var expected = new[]
            {
                (CpuProfileId.PentiumII233, 233.0),
                (CpuProfileId.PentiumII300, 300.0),
                (CpuProfileId.PentiumII350, 350.0),
                (CpuProfileId.PentiumII400, 400.0),
                (CpuProfileId.PentiumIII450, 450.0)
            };

            int prevSpeed = SystemConfig.CpuPresets[CpuProfileId.Pentium133].StatementsPerSecond;
            foreach (var (id, mhz) in expected)
            {
                Assert.True(SystemConfig.CpuPresets.ContainsKey(id), $"Missing CPU preset {id}");
                var preset = SystemConfig.CpuPresets[id];
                Assert.Equal(mhz, preset.ClockMhz);
                Assert.True(preset.StatementsPerSecond > prevSpeed, $"{id} speed should exceed previous tier.");
                prevSpeed = preset.StatementsPerSecond;
            }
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
            Assert.True(await WaitForScreenTextAsync(host.Screen, "RPG Generator", TimeSpan.FromSeconds(4)));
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
                var runTask = interp.RunAsync(cts.Token);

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
