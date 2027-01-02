using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using Xunit;

namespace stoves3.basInt.tests
{
    /// <summary>
    /// End-to-end tests for the standalone .NET 8 export pipeline:
    /// - Visual Studio .sln + Console (.csproj Exe) + Windows Desktop (Desktop/.Desktop.csproj WinExe)
    /// - build-console.bat and build-desktop.bat batch build scripts
    /// - SCREEN 12 (640x480) and SCREEN 13 (320x200) graphical apps building and executing cleanly
    /// - Multi-BAS packages calling each other via RUN / CHAIN and persisting files to drives/
    /// - Transpiler edge cases (string relational ops, SELECT CASE string ranges, LBOUND/UBOUND, GOSUB in loops + fallthrough)
    /// </summary>
    public class ExportPipelineTests
    {
        private static (int ExitCode, string StdOut, string StdErr) RunProcess(string fileName, string arguments, string workingDir, int timeoutMs = 45000, string stdin = null)
        {
            var psi = new ProcessStartInfo(fileName, arguments)
            {
                WorkingDirectory = workingDir,
                RedirectStandardInput = stdin != null,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi)!;
            if (stdin != null)
            {
                proc.StandardInput.Write(stdin);
                proc.StandardInput.Close();
            }
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            bool exited = proc.WaitForExit(timeoutMs);
            if (!exited)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                throw new TimeoutException($"Process '{fileName} {arguments}' timed out after {timeoutMs}ms.\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
            }
            return (proc.ExitCode, stdout, stderr);
        }

        [Fact]
        public void ExportedSolution_Screen12AndScreen13_BuildsConsoleAndDesktopAndRendersGraphics()
        {
            const string screen12Bas = @"
SCREEN 12
LINE (0, 0)-(639, 479), 1, BF
CIRCLE (320, 240), 100, 14
PAINT (320, 240), 14
LOCATE 1, 1: PRINT ""SCR12_OK""
END
";
            const string screen13Bas = @"
SCREEN 13
OUT &H3C8, 42
OUT &H3C9, 63: OUT &H3C9, 0: OUT &H3C9, 32
DEF SEG = &HA000
FOR y% = 0 TO 199
  FOR x% = 0 TO 319
    POKE y% * 320& + x%, 42
  NEXT x%
NEXT y%
DEF SEG
DRAW ""BM10,10 C15 R40 D20 L40 U20""
END
";
            foreach (var (name, src, expectedRgb) in new[]
            {
                ("GFX12.BAS", screen12Bas, "255;255;85"),
                ("GFX13.BAS", screen13Bas, "252;0;128")
            })
            {
                var prog = QBasicParser.Parse(src, name);
                var tr = QBasicToCSharpTranspiler.Transpile(prog);
                string proj = tr.ProgramClassName;
                string tempDir = Path.Combine(Path.GetTempPath(), $"retroqb_gfx_{proj}_{Guid.NewGuid():N}");
                try
                {
                    ConsoleAppExporter.ExportToDirectory(tempDir, prog, tr, null);

                    // Verify VS solution, Console + Desktop projects, runtime DLLs, CRT window, and batch scripts
                    Assert.True(File.Exists(Path.Combine(tempDir, $"{proj}.sln")));
                    Assert.True(File.Exists(Path.Combine(tempDir, $"{proj}.csproj")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "Desktop", $"{proj}.Desktop.csproj")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "build-console.bat")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "build-desktop.bat")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "NativeWin32CrtWindow.cs")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "StandaloneQBasicHost.cs")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "ConsoleRenderer.cs")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "lib", "stoves3.basInt.csharp.core.dll")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "lib", "stoves3.basInt.csharp.basFuncs.dll")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "lib", "stoves3.basInt.csharp.conversion.dll")));

                    string batConsole = File.ReadAllText(Path.Combine(tempDir, "build-console.bat"));
                    Assert.Contains("\r\n", batConsole);
                    Assert.Contains($"dotnet build \"{proj}.csproj\" -c Release --nologo", batConsole);

                    string batDesktop = File.ReadAllText(Path.Combine(tempDir, "build-desktop.bat"));
                    Assert.Contains("\r\n", batDesktop);
                    Assert.Contains($"dotnet build \"Desktop\\{proj}.Desktop.csproj\" -c Release --nologo", batDesktop);

                    string desktopCsproj = File.ReadAllText(Path.Combine(tempDir, "Desktop", $"{proj}.Desktop.csproj"));
                    Assert.Contains("<OutputType>WinExe</OutputType>", desktopCsproj);
                    Assert.Contains("DESKTOP_WINDOW_DEFAULT", desktopCsproj);

                    // Build entire Visual Studio solution (both Console Exe and Desktop WinExe)
                    var build = RunProcess("dotnet", $"build \"{proj}.sln\" -c Release --nologo", tempDir);
                    Assert.True(build.ExitCode == 0, $"{name} solution build failed:\n{build.StdOut}\n{build.StdErr}");
                    Assert.True(File.Exists(Path.Combine(tempDir, "bin", "Release", "net8.0", $"{proj}.dll")));
                    Assert.True(File.Exists(Path.Combine(tempDir, "Desktop", "bin", "Release", "net8.0", $"{proj}.Desktop.dll")));

                    // Execute the exported graphical Console app in ANSI mode and confirm actual RGB pixel rendering!
                    var run = RunProcess("dotnet", $"\"bin/Release/net8.0/{proj}.dll\" --ansi --cpu turbo", tempDir);
                    Assert.True(run.ExitCode == 0, $"{name} runtime execution failed:\n{run.StdOut}\n{run.StdErr}");
                    Assert.Contains(expectedRgb, run.StdOut);
                }
                finally
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void ExportedPackage_MultiBasRunAndChain_BuildsAndExecutesAcrossProgramsAndPersistsFiles()
        {
            const string entryBas = @"
OPEN ""CONFIG.DAT"" FOR OUTPUT AS #1
PRINT #1, ""READY_V1""
CLOSE #1
PRINT ""FROM_ENTRY""
RUN ""STAGE2.BAS""
";
            const string stage2Bas = @"
OPEN ""CONFIG.DAT"" FOR INPUT AS #1
LINE INPUT #1, cfg$
CLOSE #1
PRINT ""STAGE2_READ:""; cfg$
END
";
            var vfs = new VirtualFileSystem();
            vfs.WriteTextFile("C:\\QBASIC\\ENTRY.BAS", entryBas, "Program");
            vfs.WriteTextFile("C:\\QBASIC\\STAGE2.BAS", stage2Bas, "Program");

            var p1 = QBasicParser.Parse(entryBas, "ENTRY.BAS", new VfsBasSourceResolver(vfs));
            var t1 = QBasicToCSharpTranspiler.Transpile(p1);
            var p2 = QBasicParser.Parse(stage2Bas, "STAGE2.BAS", new VfsBasSourceResolver(vfs));
            var t2 = QBasicToCSharpTranspiler.Transpile(p2);

            byte[] zipBytes = ConsoleAppExporter.ExportPackageAsZip(
                "CHAINPKG.ZIP",
                new[] { new ExportedProgramUnit(p1, t1), new ExportedProgramUnit(p2, t2) },
                primaryProgram: new ExportedProgramUnit(p1, t1),
                sourceZipBytes: null,
                vfs: vfs);

            string tempDir = Path.Combine(Path.GetTempPath(), $"retroqb_chain_{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(tempDir);
                using (var z = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
                    z.ExtractToDirectory(tempDir, overwriteFiles: true);

                var build = RunProcess("dotnet", "build \"CHAINPKG.sln\" -c Release --nologo", tempDir);
                Assert.True(build.ExitCode == 0, $"Multi-BAS solution build failed:\n{build.StdOut}\n{build.StdErr}");
                Assert.DoesNotContain("warning CS", build.StdOut);

                string programCs = File.ReadAllText(Path.Combine(tempDir, "Program.cs"));
                Assert.Contains("ShowCrtLauncherMenu", programCs);

                var listRun = RunProcess("dotnet", "\"bin/Release/net8.0/CHAINPKG.dll\" --list", tempDir);
                Assert.Equal(0, listRun.ExitCode);
                Assert.Contains("ENTRY.BAS", listRun.StdOut);
                Assert.Contains("STAGE2.BAS", listRun.StdOut);

                // Multi-BAS launch with no program argument opens the launcher, handles invalid choice,
                // runs ENTRY.BAS -> RUN "STAGE2.BAS", returns to launcher, and exits on 0.
                var launcherRun = RunProcess("dotnet", "\"bin/Release/net8.0/CHAINPKG.dll\" --cpu turbo", tempDir, stdin: "99\n1\n0\n");
                Assert.True(launcherRun.ExitCode == 0, $"Multi-BAS launcher execution failed:\n{launcherRun.StdOut}\n{launcherRun.StdErr}");
                Assert.Contains("Program Launcher", launcherRun.StdOut);
                Assert.Contains("1. ENTRY.BAS", launcherRun.StdOut);
                Assert.Contains("2. STAGE2.BAS", launcherRun.StdOut);
                Assert.Contains("0. Exit", launcherRun.StdOut);
                Assert.Contains("Invalid selection '99'", launcherRun.StdOut);
                Assert.Contains("STAGE2_READ:READY_V1", launcherRun.StdOut);
                Assert.Contains("Last run: ENTRY.BAS finished.", launcherRun.StdOut);
                int menuCount = launcherRun.StdOut.Split("Program Launcher").Length - 1;
                Assert.True(menuCount >= 3, $"Expected launcher menu to show initially, after invalid input, and after return (actual count: {menuCount}).\n{launcherRun.StdOut}");

                // Verify files written by ENTRY.BAS persisted to output drives/C/QBASIC/CONFIG.DAT
                string persistedCfg = Path.Combine(tempDir, "bin", "Release", "net8.0", "drives", "C", "QBASIC", "CONFIG.DAT");
                Assert.True(File.Exists(persistedCfg), "CONFIG.DAT should be persisted back to drives/C/QBASIC/");
                Assert.Contains("READY_V1", File.ReadAllText(persistedCfg));

                // Direct CLI launch skips the launcher and runs directly
                File.Delete(persistedCfg);
                var directRun = RunProcess("dotnet", "\"bin/Release/net8.0/CHAINPKG.dll\" ENTRY.BAS --cpu turbo", tempDir);
                Assert.True(directRun.ExitCode == 0, $"Direct CLI execution failed:\n{directRun.StdOut}\n{directRun.StdErr}");
                Assert.DoesNotContain("Program Launcher", directRun.StdOut);
                Assert.Contains("STAGE2_READ:READY_V1", directRun.StdOut);
                Assert.True(File.Exists(persistedCfg), "CONFIG.DAT should be persisted on direct CLI run as well");
                Assert.Contains("READY_V1", File.ReadAllText(persistedCfg));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void TranspilerAndExport_StringComparisons_LboundUbound_AndFallthroughGosubInLoops_CompileAndRun()
        {
            const string bas = @"
DIM SHARED arr(1 TO 4) AS INTEGER
arr(1) = 10: arr(4) = 40
k$ = ""5""
SELECT CASE k$
  CASE ""0"" TO ""9""
    PRINT ""DIGIT""
  CASE IS > ""M""
    PRINT ""HIGH""
END SELECT
IF ""B"" > ""A"" THEN PRINT ""STR_GT_OK""
RunSub
END

SUB RunSub
  DIM n AS INTEGER
  n = 0
  DO WHILE n < 1
    GOSUB FirstStep
    GOSUB SecondStep
    n = n + 1
  LOOP
  PRINT ""BOUNDS:""; LBOUND(arr); UBOUND(arr)
  EXIT SUB
FirstStep:
  PRINT ""STEP1""
SecondStep:
  PRINT ""STEP2""
  RETURN
END SUB
";
            var prog = QBasicParser.Parse(bas, "EDGE_EXPORT.BAS");
            var tr = QBasicToCSharpTranspiler.Transpile(prog);
            Assert.Contains("string.CompareOrdinal", tr.CSharpCode);
            Assert.Contains("LBOUND(\"ARR\")", tr.CSharpCode);
            Assert.Contains("UBOUND(\"ARR\")", tr.CSharpCode);
            Assert.Contains("GOSUB_SECONDSTEP();", tr.CSharpCode);

            string tempDir = Path.Combine(Path.GetTempPath(), $"retroqb_edge_{Guid.NewGuid():N}");
            try
            {
                ConsoleAppExporter.ExportToDirectory(tempDir, prog, tr, null);
                var build = RunProcess("dotnet", "build \"EDGE_EXPORT.sln\" -c Release --nologo", tempDir);
                Assert.True(build.ExitCode == 0, $"Edge export build failed:\n{build.StdOut}\n{build.StdErr}");

                var run = RunProcess("dotnet", "\"bin/Release/net8.0/EDGE_EXPORT.dll\" --cpu turbo", tempDir);
                Assert.True(run.ExitCode == 0, $"Edge export execution failed:\n{run.StdOut}\n{run.StdErr}");
                Assert.Contains("DIGIT", run.StdOut);
                Assert.Contains("STR_GT_OK", run.StdOut);
                Assert.Contains("STEP1", run.StdOut);
                Assert.Contains("STEP2", run.StdOut);
                Assert.Contains("BOUNDS: 1  4", run.StdOut);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void TranspilerAndExport_NestedGosubInSelectCase_SameNameSub_AndFreString_BuildsWithZeroErrorsAndWarnings()
        {
            const string bas = @"
DECLARE SUB MARBLES ()
DIM SHARED OUT$, D$
OUT$ = """"
D$ = ""s""
A$ = ""s""
DONE = 0
DO
  SELECT CASE A$
    CASE ""x""
SKIP2:
      DONE = 1
    CASE IS = D$
      GOSUB CHANCE
      GOTO SKIP2
CHANCE:
      OUT$ = OUT$ + ""CHANCE_OK""
      RETURN
    CASE ELSE
      GOSUB CHANCEO
      DONE = 1
CHANCEO:
      OUT$ = OUT$ + ""OTHER""
      RETURN
  END SELECT
LOOP UNTIL DONE = 1
PRINT OUT$; "" FRE:""; FRE(""""); FRE(0)
MARBLES
END

SUB MARBLES
  PRINT ""SUB_MARBLES_OK""
END SUB
";
            var prog = QBasicParser.Parse(bas, "MARBLES.BAS");
            var tr = QBasicToCSharpTranspiler.Transpile(prog);
            Assert.Contains("void GOSUB_CHANCE()", tr.CSharpCode);
            Assert.Contains("void GOSUB_CHANCEO()", tr.CSharpCode);
            Assert.Contains("private void SUB_MARBLES()", tr.CSharpCode);

            string tempDir = Path.Combine(Path.GetTempPath(), $"retroqb_ms_nested_{Guid.NewGuid():N}");
            try
            {
                ConsoleAppExporter.ExportToDirectory(tempDir, prog, tr, null);
                var build = RunProcess("dotnet", "build \"MARBLES.sln\" -c Release --nologo", tempDir);
                Assert.True(build.ExitCode == 0, $"Nested GOSUB / same-name SUB build failed:\n{build.StdOut}\n{build.StdErr}");
                Assert.DoesNotContain("warning CS", build.StdOut);

                var run = RunProcess("dotnet", "\"bin/Release/net8.0/MARBLES.dll\" --cpu turbo", tempDir);
                Assert.True(run.ExitCode == 0, $"Execution failed:\n{run.StdOut}\n{run.StdErr}");
                Assert.Contains("CHANCE_OK", run.StdOut);
                Assert.Contains("SUB_MARBLES_OK", run.StdOut);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public void ExportedApp_HonorsInitialConfig_AndUsesWaveOutSpeakerAndOptimizedRenderers()
        {
            const string bas = @"
PRINT ""CONFIG_TEST""
SOUND 440, 2
END
";
            var prog = QBasicParser.Parse(bas, "CFG_TEST.BAS");
            var tr = QBasicToCSharpTranspiler.Transpile(prog);
            var cfg = new SystemConfig
            {
                CpuProfileId = CpuProfileId.PentiumIII1400,
                PcSpeakerEnabled = true,
                PcSpeakerVolume = 0.35,
                SoundCardEnabled = true,
                SoundCardVolume = 0.70,
                CrtScanlines = false,
                AuthenticSleepTiming = false,
                MonitorProfileId = MonitorProfileId.VgaColor
            };

            string tempDir = Path.Combine(Path.GetTempPath(), $"retroqb_cfg_{Guid.NewGuid():N}");
            try
            {
                ConsoleAppExporter.ExportToDirectory(tempDir, prog, tr, null, initialConfig: cfg);

                string programCs = File.ReadAllText(Path.Combine(tempDir, "Program.cs"));
                Assert.Contains("CpuProfileId cpuProfile = CpuProfileId.PentiumIII1400;", programCs);
                Assert.Contains("bool scanlines = false;", programCs);
                Assert.Contains("host.Config.PcSpeakerVolume = 0.35;", programCs);
                Assert.Contains("host.Config.SoundCardVolume = 0.70;", programCs);
                Assert.Contains("host.Config.AuthenticSleepTiming = false;", programCs);
                Assert.Contains("ApplyExportedConfig(host, cpuProfile, scanlines);", programCs);

                string readme = File.ReadAllText(Path.Combine(tempDir, "README.md"));
                Assert.Contains("Pentium III @ 1.4 GHz (133 MHz FSB)", readme);

                string hostCs = File.ReadAllText(Path.Combine(tempDir, "StandaloneQBasicHost.cs"));
                Assert.Contains("timeBeginPeriod(1)", hostCs);
                Assert.Contains("waveOutOpen", hostCs);
                Assert.Contains("SynthesizePcSpeakerPcm", hostCs);
                Assert.DoesNotContain("Console.Beep", hostCs);

                string winCs = File.ReadAllText(Path.Combine(tempDir, "NativeWin32CrtWindow.cs"));
                Assert.Contains("ReleaseBackBuffer()", winCs);
                Assert.Contains("_backDc", winCs);

                string consoleCs = File.ReadAllText(Path.Combine(tempDir, "ConsoleRenderer.cs"));
                Assert.Contains("if (!force && now - _lastRenderTick < 33) return;", consoleCs);
                Assert.Contains("Console.Write(run.ToString());", consoleCs);

                var build = RunProcess("dotnet", "build \"CFG_TEST.sln\" -c Release --nologo", tempDir);
                Assert.True(build.ExitCode == 0, $"Config export build failed:\n{build.StdOut}\n{build.StdErr}");
                Assert.DoesNotContain("warning CS", build.StdOut);

                var helpRun = RunProcess("dotnet", "\"bin/Release/net8.0/CFG_TEST.dll\" --help", tempDir);
                Assert.Equal(0, helpRun.ExitCode);
                Assert.Contains("Pentium III @ 1.4 GHz (133 MHz FSB)", helpRun.StdOut);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
