using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using stoves3.basInt.csharp.basFuncs;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    public sealed record ExportedProgramUnit(QBasicProgram Program, TranspileResult Transpiled);

    /// <summary>
    /// Exports a transpiled QBasic program (or an entire multi-program ZIP package) + self-contained
    /// .NET 8.0 Visual Studio Solution (Console App with native Windows CRT graphics + Windows Desktop WinExe App)
    /// + RetroQB virtual PC runtime DLLs + batch build scripts + virtual drive dependencies / runtime-generated
    /// artifacts as a standalone, ready-to-compile .zip archive or directory.
    /// </summary>
    public static class ConsoleAppExporter
    {
        public static byte[] ExportAsZip(QBasicProgram program, TranspileResult transpiled, VirtualFileSystem vfs = null, SystemConfig initialConfig = null)
        {
            var unit = new ExportedProgramUnit(program, transpiled);
            return ExportPackageAsZip(program?.Name, new[] { unit }, primaryProgram: unit, sourceZipBytes: null, vfs: vfs, initialConfig: initialConfig);
        }

        public static byte[] ExportPackageAsZip(
            string packageName,
            IReadOnlyList<ExportedProgramUnit> programs,
            ExportedProgramUnit primaryProgram = null,
            byte[] sourceZipBytes = null,
            VirtualFileSystem vfs = null,
            SystemConfig initialConfig = null)
        {
            if (programs == null || programs.Count == 0)
                throw new ArgumentException("At least one program is required for export.", nameof(programs));

            // Sort deterministically by filename so exporting from any .BAS entry in the same ZIP yields identical output
            var ordered = programs
                .Where(p => p?.Program != null && p.Transpiled != null)
                .GroupBy(p => Path.GetFileName(p.Program.Name ?? "PROGRAM.BAS").ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(p => Path.GetFileName(p.Program.Name ?? "PROGRAM.BAS"), StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ordered.Count == 0)
                throw new ArgumentException("No valid transpiled programs were provided.", nameof(programs));

            // Guarantee unique C# class names across all bundled .BAS files
            var resolved = new List<(string ClassName, string FileName, QBasicProgram Program, TranspileResult Transpiled)>();
            var usedClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var unit in ordered)
            {
                string fileName = string.IsNullOrWhiteSpace(unit.Program.Name) ? "PROGRAM.BAS" : Path.GetFileName(unit.Program.Name).ToUpperInvariant();
                string baseCls = string.IsNullOrWhiteSpace(unit.Transpiled.ProgramClassName)
                    ? QBasicToCSharpTranspiler.SanitizeClassName(fileName)
                    : unit.Transpiled.ProgramClassName;
                string cls = baseCls;
                int suffix = 2;
                while (!usedClasses.Add(cls))
                    cls = $"{baseCls}_{suffix++}";
                resolved.Add((cls, fileName, unit.Program, unit.Transpiled));
            }

            // Pick deterministic package name and primary entry point
            string rawPkgName = string.IsNullOrWhiteSpace(packageName) ? resolved[0].FileName : packageName;
            string projName = QBasicToCSharpTranspiler.SanitizeClassName(rawPkgName);
            var primary = SelectPrimaryUnit(resolved, rawPkgName, primaryProgram);
            string initialDosDir = string.IsNullOrWhiteSpace(vfs?.CurrentDirectory) ? "\\QBASIC" : vfs.CurrentDirectory;

            // Collect embedded source files (original ZIP entries + any bundled .BAS sources)
            var sourceFiles = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (sourceZipBytes is { Length: > 0 })
            {
                try
                {
                    using var zms = new MemoryStream(sourceZipBytes, writable: false);
                    using var srcZip = new ZipArchive(zms, ZipArchiveMode.Read);
                    var nonDir = srcZip.Entries
                        .Where(e => !string.IsNullOrEmpty(e.Name) && !ShouldIgnoreZipEntry(e.FullName))
                        .ToList();
                    string commonPrefix = FindCommonRootPrefix(nonDir.Select(e => e.FullName).ToList());
                    foreach (var entry in nonDir)
                    {
                        string rel = SanitizeZipRelPath(entry.FullName, commonPrefix);
                        if (string.IsNullOrEmpty(rel)) continue;
                        using var es = entry.Open();
                        using var copy = new MemoryStream();
                        es.CopyTo(copy);
                        sourceFiles[rel] = copy.ToArray();
                    }
                }
                catch (InvalidDataException)
                {
                    // Fall through and embed individual .BAS sources below
                }
            }

            foreach (var r in resolved)
            {
                bool alreadyPresent = sourceFiles.Keys.Any(k => Path.GetFileName(k).Equals(r.FileName, StringComparison.OrdinalIgnoreCase));
                if (!alreadyPresent)
                    sourceFiles[r.FileName] = Encoding.UTF8.GetBytes(r.Program.SourceText ?? string.Empty);
            }

            // Build virtual drive file list: start from original ZIP assets, then overlay live VFS files
            // so runtime-created prerequisite artifacts (e.g. SETUP.BAS config files) are always included and latest.
            var driveFiles = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in sourceFiles)
            {
                string driveRel = $"drives/C/QBASIC/{kv.Key.Replace('\\', '/').TrimStart('/')}";
                driveFiles[driveRel] = kv.Value;
            }
            if (vfs != null)
            {
                foreach (var file in vfs.GetAllFiles())
                {
                    string relDir = file.Directory.Trim('\\').Replace('\\', '/');
                    string path = string.IsNullOrEmpty(relDir)
                        ? $"drives/{file.DriveLetter}/{file.FileName}"
                        : $"drives/{file.DriveLetter}/{relDir}/{file.FileName}";
                    driveFiles[path] = file.Content ?? Array.Empty<byte>();
                }
            }

            var engineDlls = CollectEngineDlls();
            var programList = resolved.Select(r => (r.ClassName, r.FileName)).ToList();
            var sourceRelList = sourceFiles.Keys.ToList();

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddTextEntry(zip, $"{projName}.sln", GenerateSolutionFile(projName));
                AddTextEntry(zip, $"{projName}.csproj", GenerateCsproj(projName, sourceRelList));
                AddTextEntry(zip, $"Desktop/{projName}.Desktop.csproj", GenerateDesktopCsproj(projName, sourceRelList));
                AddTextEntry(zip, "build-console.bat", GenerateBuildConsoleBatch(projName));
                AddTextEntry(zip, "build-desktop.bat", GenerateBuildDesktopBatch(projName));
                AddTextEntry(zip, "Program.cs", GenerateEntryPoint(projName, primary.ClassName, primary.FileName, initialDosDir, programList, initialConfig));
                AddTextEntry(zip, "StandaloneQBasicHost.cs", ConsoleAppRuntimeTemplates.GenerateStandaloneHost());
                AddTextEntry(zip, "NativeWin32CrtWindow.cs", ConsoleAppRuntimeTemplates.GenerateNativeWin32CrtWindow());
                AddTextEntry(zip, "ConsoleRenderer.cs", ConsoleAppRuntimeTemplates.GenerateConsoleRenderer());
                AddTextEntry(zip, "QBasicProgramBase.cs", GenerateRuntimeBase());
                AddTextEntry(zip, "README.md", GenerateReadme(projName, rawPkgName, primary.FileName, programList, initialConfig));

                foreach (var r in resolved)
                {
                    string code = r.Transpiled.CSharpCode ?? string.Empty;
                    if (!string.Equals(r.ClassName, r.Transpiled.ProgramClassName, StringComparison.Ordinal))
                    {
                        code = code.Replace($"public class {r.Transpiled.ProgramClassName} : QBasicProgramBase", $"public class {r.ClassName} : QBasicProgramBase");
                    }
                    AddTextEntry(zip, $"{r.ClassName}.cs", code);
                }

                foreach (var kv in engineDlls)
                {
                    AddBinaryEntry(zip, $"lib/{kv.Key}", kv.Value);
                }

                foreach (var kv in sourceFiles)
                {
                    AddBinaryEntry(zip, $"source/{kv.Key.Replace('\\', '/')}", kv.Value);
                }

                foreach (var kv in driveFiles)
                {
                    AddBinaryEntry(zip, kv.Key, kv.Value);
                }
            }
            return ms.ToArray();
        }

        public static void ExportToDirectory(string outputDirectory, QBasicProgram program, TranspileResult transpiled, VirtualFileSystem vfs = null, SystemConfig initialConfig = null)
        {
            Directory.CreateDirectory(outputDirectory);
            byte[] zipBytes = ExportAsZip(program, transpiled, vfs, initialConfig: initialConfig);
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            zip.ExtractToDirectory(outputDirectory, overwriteFiles: true);
        }

        private static SortedDictionary<string, byte[]> CollectEngineDlls()
        {
            var result = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            (string FileName, Assembly Asm)[] specs =
            {
                ("stoves3.basInt.csharp.core.dll", typeof(VirtualScreenBuffer).Assembly),
                ("stoves3.basInt.csharp.basFuncs.dll", typeof(QBasicLibrary).Assembly),
                ("stoves3.basInt.csharp.conversion.dll", typeof(QBasicInterpreter).Assembly)
            };

            foreach (var (fileName, asm) in specs)
            {
                string path = null;
                try
                {
                    if (!string.IsNullOrEmpty(asm.Location) && File.Exists(asm.Location))
                        path = asm.Location;
                }
                catch { }

                if (string.IsNullOrEmpty(path))
                {
                    string candidate = Path.Combine(AppContext.BaseDirectory, fileName);
                    if (File.Exists(candidate)) path = candidate;
                }

                if (string.IsNullOrEmpty(path))
                    throw new FileNotFoundException($"Unable to locate RetroQB runtime assembly '{fileName}' required for standalone export.", fileName);

                result[fileName] = File.ReadAllBytes(path);
            }
            return result;
        }

        private static string DeterministicGuid(string seed)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed ?? string.Empty));
            byte[] guidBytes = new byte[16];
            Array.Copy(hash, guidBytes, 16);
            guidBytes[6] = (byte)((guidBytes[6] & 0x0F) | 0x40);
            guidBytes[8] = (byte)((guidBytes[8] & 0x3F) | 0x80);
            return new Guid(guidBytes).ToString("B").ToUpperInvariant();
        }

        private static (string ClassName, string FileName, QBasicProgram Program, TranspileResult Transpiled) SelectPrimaryUnit(
            List<(string ClassName, string FileName, QBasicProgram Program, TranspileResult Transpiled)> resolved,
            string packageName,
            ExportedProgramUnit explicitPrimary)
        {
            if (explicitPrimary?.Program != null)
            {
                string target = Path.GetFileName(explicitPrimary.Program.Name ?? string.Empty);
                var match = resolved.FirstOrDefault(r => r.FileName.Equals(target, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(match.ClassName)) return match;
            }

            string pkgBase = Path.GetFileNameWithoutExtension(packageName ?? string.Empty);
            if (!string.IsNullOrEmpty(pkgBase))
            {
                var pkgMatch = resolved.FirstOrDefault(r => Path.GetFileNameWithoutExtension(r.FileName).Equals(pkgBase, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(pkgMatch.ClassName)) return pkgMatch;
            }

            var mainMatch = resolved.FirstOrDefault(r => r.FileName.Equals("MAIN.BAS", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(mainMatch.ClassName)) return mainMatch;

            var nonSetup = resolved.Where(r => !Path.GetFileNameWithoutExtension(r.FileName).Equals("SETUP", StringComparison.OrdinalIgnoreCase)).ToList();
            var pool = nonSetup.Count > 0 ? nonSetup : resolved;
            return pool.OrderByDescending(r => r.Program.SourceLines?.Length ?? 0).ThenBy(r => r.FileName, StringComparer.OrdinalIgnoreCase).First();
        }

        private static bool ShouldIgnoreZipEntry(string fullName)
        {
            string norm = (fullName ?? string.Empty).Replace('\\', '/');
            return norm.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                || norm.EndsWith(".DS_Store", StringComparison.OrdinalIgnoreCase);
        }

        private static string FindCommonRootPrefix(List<string> fullNames)
        {
            if (fullNames.Count == 0) return string.Empty;
            var parts = fullNames.Select(n => n.Replace('\\', '/').TrimStart('/').Split('/')).ToList();
            if (parts.Any(p => p.Length < 2)) return string.Empty;
            string first = parts[0][0];
            return parts.All(p => p[0].Equals(first, StringComparison.OrdinalIgnoreCase)) ? first + "/" : string.Empty;
        }

        private static string SanitizeZipRelPath(string fullName, string commonPrefix)
        {
            string norm = (fullName ?? string.Empty).Replace('\\', '/').TrimStart('/');
            if (!string.IsNullOrEmpty(commonPrefix) && norm.StartsWith(commonPrefix, StringComparison.OrdinalIgnoreCase))
                norm = norm[commonPrefix.Length..];
            var clean = norm.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Where(seg => seg != "." && seg != "..")
                .ToList();
            return string.Join("/", clean);
        }

        private static void AddTextEntry(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            sw.Write(content);
        }

        private static void AddBinaryEntry(ZipArchive zip, string path, byte[] bytes)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var es = entry.Open();
            var data = bytes ?? Array.Empty<byte>();
            es.Write(data, 0, data.Length);
        }

        private static string EscapeXml(string s) => (s ?? string.Empty)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");

        private static string EscapeCSharpString(string s) => (s ?? string.Empty)
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"");

        private static string GenerateSolutionFile(string projectName)
        {
            const string csProjType = "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";
            string consoleGuid = DeterministicGuid($"console:{projectName}");
            string desktopGuid = DeterministicGuid($"desktop:{projectName}");

            var sb = new StringBuilder();
            sb.Append("\r\n");
            sb.Append("Microsoft Visual Studio Solution File, Format Version 12.00\r\n");
            sb.Append("# Visual Studio Version 17\r\n");
            sb.Append("VisualStudioVersion = 17.8.34330.188\r\n");
            sb.Append("MinimumVisualStudioVersion = 10.0.40219.1\r\n");
            sb.Append($"Project(\"{csProjType}\") = \"{projectName}\", \"{projectName}.csproj\", \"{consoleGuid}\"\r\n");
            sb.Append("EndProject\r\n");
            sb.Append($"Project(\"{csProjType}\") = \"{projectName}.Desktop\", \"Desktop\\{projectName}.Desktop.csproj\", \"{desktopGuid}\"\r\n");
            sb.Append("EndProject\r\n");
            sb.Append("Global\r\n");
            sb.Append("\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\r\n");
            sb.Append("\t\tDebug|Any CPU = Debug|Any CPU\r\n");
            sb.Append("\t\tRelease|Any CPU = Release|Any CPU\r\n");
            sb.Append("\tEndGlobalSection\r\n");
            sb.Append("\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\r\n");
            sb.Append($"\t\t{consoleGuid}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n");
            sb.Append($"\t\t{consoleGuid}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n");
            sb.Append($"\t\t{consoleGuid}.Release|Any CPU.ActiveCfg = Release|Any CPU\r\n");
            sb.Append($"\t\t{consoleGuid}.Release|Any CPU.Build.0 = Release|Any CPU\r\n");
            sb.Append($"\t\t{desktopGuid}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n");
            sb.Append($"\t\t{desktopGuid}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n");
            sb.Append($"\t\t{desktopGuid}.Release|Any CPU.ActiveCfg = Release|Any CPU\r\n");
            sb.Append($"\t\t{desktopGuid}.Release|Any CPU.Build.0 = Release|Any CPU\r\n");
            sb.Append("\tEndGlobalSection\r\n");
            sb.Append("\tGlobalSection(SolutionProperties) = preSolution\r\n");
            sb.Append("\t\tHideSolutionNode = FALSE\r\n");
            sb.Append("\tEndGlobalSection\r\n");
            sb.Append("EndGlobal\r\n");
            return sb.ToString();
        }

        private static string GenerateCsproj(string projectName, IReadOnlyList<string> sourceRelPaths)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
            sb.AppendLine("  <PropertyGroup>");
            sb.AppendLine("    <OutputType>Exe</OutputType>");
            sb.AppendLine("    <TargetFramework>net8.0</TargetFramework>");
            sb.AppendLine($"    <AssemblyName>{EscapeXml(projectName)}</AssemblyName>");
            sb.AppendLine("    <RootNamespace>GeneratedQBasicApp</RootNamespace>");
            sb.AppendLine("    <Nullable>disable</Nullable>");
            sb.AppendLine("    <NoWarn>$(NoWarn);CS0162;CS0164;CS0414;CS0219</NoWarn>");
            sb.AppendLine("    <DefaultItemExcludes>$(DefaultItemExcludes);Desktop\\**</DefaultItemExcludes>");
            sb.AppendLine("  </PropertyGroup>");
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.core\">");
            sb.AppendLine("      <HintPath>lib\\stoves3.basInt.csharp.core.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.basFuncs\">");
            sb.AppendLine("      <HintPath>lib\\stoves3.basInt.csharp.basFuncs.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.conversion\">");
            sb.AppendLine("      <HintPath>lib\\stoves3.basInt.csharp.conversion.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("  </ItemGroup>");
            if (sourceRelPaths != null && sourceRelPaths.Count > 0)
            {
                sb.AppendLine("  <ItemGroup>");
                foreach (var rel in sourceRelPaths)
                {
                    string winRel = EscapeXml(rel.Replace('/', '\\'));
                    sb.AppendLine($"    <None Remove=\"source\\{winRel}\" />");
                    sb.AppendLine($"    <EmbeddedResource Include=\"source\\{winRel}\" />");
                }
                sb.AppendLine("  </ItemGroup>");
            }
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <None Update=\"drives\\**\\*\">");
            sb.AppendLine("      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>");
            sb.AppendLine("    </None>");
            sb.AppendLine("  </ItemGroup>");
            sb.AppendLine("</Project>");
            return sb.ToString();
        }

        private static string GenerateDesktopCsproj(string projectName, IReadOnlyList<string> sourceRelPaths)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
            sb.AppendLine("  <PropertyGroup>");
            sb.AppendLine("    <OutputType>WinExe</OutputType>");
            sb.AppendLine("    <TargetFramework>net8.0</TargetFramework>");
            sb.AppendLine($"    <AssemblyName>{EscapeXml(projectName)}.Desktop</AssemblyName>");
            sb.AppendLine("    <RootNamespace>GeneratedQBasicApp</RootNamespace>");
            sb.AppendLine("    <Nullable>disable</Nullable>");
            sb.AppendLine("    <NoWarn>$(NoWarn);CS0162;CS0164;CS0414;CS0219</NoWarn>");
            sb.AppendLine("    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>");
            sb.AppendLine("    <DefineConstants>$(DefineConstants);DESKTOP_WINDOW_DEFAULT</DefineConstants>");
            sb.AppendLine("  </PropertyGroup>");
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <Compile Include=\"..\\*.cs\" Link=\"%(Filename)%(Extension)\" />");
            sb.AppendLine("  </ItemGroup>");
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.core\">");
            sb.AppendLine("      <HintPath>..\\lib\\stoves3.basInt.csharp.core.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.basFuncs\">");
            sb.AppendLine("      <HintPath>..\\lib\\stoves3.basInt.csharp.basFuncs.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("    <Reference Include=\"stoves3.basInt.csharp.conversion\">");
            sb.AppendLine("      <HintPath>..\\lib\\stoves3.basInt.csharp.conversion.dll</HintPath>");
            sb.AppendLine("    </Reference>");
            sb.AppendLine("  </ItemGroup>");
            if (sourceRelPaths != null && sourceRelPaths.Count > 0)
            {
                sb.AppendLine("  <ItemGroup>");
                foreach (var rel in sourceRelPaths)
                {
                    string winRel = EscapeXml(rel.Replace('/', '\\'));
                    sb.AppendLine($"    <EmbeddedResource Include=\"..\\source\\{winRel}\" Link=\"source\\{winRel}\" />");
                }
                sb.AppendLine("  </ItemGroup>");
            }
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <None Include=\"..\\drives\\**\\*\" Link=\"drives\\%(RecursiveDir)%(Filename)%(Extension)\">");
            sb.AppendLine("      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>");
            sb.AppendLine("    </None>");
            sb.AppendLine("  </ItemGroup>");
            sb.AppendLine("</Project>");
            return sb.ToString();
        }

        private static string GenerateBuildConsoleBatch(string projectName)
        {
            var sb = new StringBuilder();
            sb.Append("@echo off\r\n");
            sb.Append("setlocal\r\n");
            sb.Append("cd /d \"%~dp0\"\r\n");
            sb.Append($"echo Building {projectName} (.NET 8 Console App with CRT Graphics Support)...\r\n");
            sb.Append($"dotnet build \"{projectName}.csproj\" -c Release --nologo\r\n");
            sb.Append("if errorlevel 1 (\r\n");
            sb.Append("    echo.\r\n");
            sb.Append("    echo Build FAILED. Ensure the .NET 8.0 SDK is installed: https://dotnet.microsoft.com/download/dotnet/8.0\r\n");
            sb.Append("    if /i not \"%~1\"==\"--no-pause\" pause\r\n");
            sb.Append("    exit /b 1\r\n");
            sb.Append(")\r\n");
            sb.Append("echo.\r\n");
            sb.Append("echo Build succeeded!\r\n");
            sb.Append($"echo Console build output: \"%~dp0bin\\Release\\net8.0\\{projectName}.exe\"\r\n");
            sb.Append($"echo Run with: \"bin\\Release\\net8.0\\{projectName}.exe\"\r\n");
            sb.Append("echo   (Graphical SCREEN 1-13 apps open a crisp Windows CRT window automatically; pass --ansi for terminal graphics or --window for windowed text mode.)\r\n");
            sb.Append("if /i not \"%~1\"==\"--no-pause\" pause\r\n");
            return sb.ToString();
        }

        private static string GenerateBuildDesktopBatch(string projectName)
        {
            var sb = new StringBuilder();
            sb.Append("@echo off\r\n");
            sb.Append("setlocal\r\n");
            sb.Append("cd /d \"%~dp0\"\r\n");
            sb.Append($"echo Building {projectName}.Desktop (.NET 8 Windows Desktop CRT App - WinExe)...\r\n");
            sb.Append($"dotnet build \"Desktop\\{projectName}.Desktop.csproj\" -c Release --nologo\r\n");
            sb.Append("if errorlevel 1 (\r\n");
            sb.Append("    echo.\r\n");
            sb.Append("    echo Build FAILED. Ensure the .NET 8.0 SDK is installed: https://dotnet.microsoft.com/download/dotnet/8.0\r\n");
            sb.Append("    if /i not \"%~1\"==\"--no-pause\" pause\r\n");
            sb.Append("    exit /b 1\r\n");
            sb.Append(")\r\n");
            sb.Append("echo.\r\n");
            sb.Append("echo Build succeeded!\r\n");
            sb.Append($"echo Windows Desktop output: \"%~dp0Desktop\\bin\\Release\\net8.0\\{projectName}.Desktop.exe\"\r\n");
            sb.Append($"echo Launch directly without a console window: \"Desktop\\bin\\Release\\net8.0\\{projectName}.Desktop.exe\"\r\n");
            sb.Append("if /i not \"%~1\"==\"--no-pause\" pause\r\n");
            return sb.ToString();
        }

        private static string GenerateEntryPoint(
            string projectName,
            string primaryClassName,
            string primaryFileName,
            string initialDosDir,
            IReadOnlyList<(string ClassName, string FileName)> programs,
            SystemConfig initialConfig = null)
        {
            var cfg = initialConfig ?? new SystemConfig();
            string defaultCpuLiteral = $"CpuProfileId.{cfg.CpuProfileId}";
            string defaultMonitorLiteral = $"MonitorProfileId.{cfg.MonitorProfileId}";
            string defaultScanlinesLiteral = cfg.CrtScanlines ? "true" : "false";
            string defaultAuthSleepLiteral = cfg.AuthenticSleepTiming ? "true" : "false";
            string defaultSpkEnabledLiteral = cfg.PcSpeakerEnabled ? "true" : "false";
            string defaultSpkVolLiteral = cfg.PcSpeakerVolume.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string defaultSndEnabledLiteral = cfg.SoundCardEnabled ? "true" : "false";
            string defaultSndVolLiteral = cfg.SoundCardVolume.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string defaultSpeedMultLiteral = cfg.SpeedMultiplier.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using System.IO;");
            sb.AppendLine("using System.Threading;");
            sb.AppendLine("using System.Threading.Tasks;");
            sb.AppendLine("using stoves3.basInt.csharp.conversion;");
            sb.AppendLine("using stoves3.basInt.csharp.core;");
            sb.AppendLine();
            sb.AppendLine("namespace GeneratedQBasicApp");
            sb.AppendLine("{");
            sb.AppendLine("    internal static class Program");
            sb.AppendLine("    {");
            sb.AppendLine("        private static readonly Dictionary<string, Func<QBasicProgramBase>> BundledPrograms = new(StringComparer.OrdinalIgnoreCase)");
            sb.AppendLine("        {");
            foreach (var p in programs)
            {
                string bare = Path.GetFileNameWithoutExtension(p.FileName);
                sb.AppendLine($"            [\"{EscapeCSharpString(p.FileName)}\"] = () => new {p.ClassName}(),");
                if (!bare.Equals(p.FileName, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeCSharpString(bare)}\"] = () => new {p.ClassName}(),");
                if (!p.ClassName.Equals(p.FileName, StringComparison.OrdinalIgnoreCase) && !p.ClassName.Equals(bare, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeCSharpString(p.ClassName)}\"] = () => new {p.ClassName}(),");
            }
            sb.AppendLine("        };");
            sb.AppendLine();
            sb.AppendLine("        private static readonly Dictionary<string, string> BundledBasFiles = new(StringComparer.OrdinalIgnoreCase)");
            sb.AppendLine("        {");
            foreach (var p in programs)
            {
                string bare = Path.GetFileNameWithoutExtension(p.FileName);
                sb.AppendLine($"            [\"{EscapeCSharpString(p.FileName)}\"] = \"{EscapeCSharpString(p.FileName)}\",");
                if (!bare.Equals(p.FileName, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeCSharpString(bare)}\"] = \"{EscapeCSharpString(p.FileName)}\",");
                if (!p.ClassName.Equals(p.FileName, StringComparison.OrdinalIgnoreCase) && !p.ClassName.Equals(bare, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeCSharpString(p.ClassName)}\"] = \"{EscapeCSharpString(p.FileName)}\",");
            }
            sb.AppendLine("        };");
            sb.AppendLine();
            sb.AppendLine("        private static readonly string[] BundledBasOrder = new[]");
            sb.AppendLine("        {");
            foreach (var p in programs)
            {
                sb.AppendLine($"            \"{EscapeCSharpString(p.FileName)}\",");
            }
            sb.AppendLine("        };");
            sb.AppendLine();
            sb.AppendLine("        private static Func<QBasicProgramBase> ResolveProgram(string name)");
            sb.AppendLine("        {");
            sb.AppendLine("            string raw = (name ?? string.Empty).Trim().Replace('\\\\', '/');");
            sb.AppendLine("            int colon = raw.IndexOf(':');");
            sb.AppendLine("            if (colon >= 0) raw = raw[(colon + 1)..];");
            sb.AppendLine("            string key = Path.GetFileName(raw).Trim();");
            sb.AppendLine("            if (BundledPrograms.TryGetValue(key, out var factory)) return factory;");
            sb.AppendLine("            string noExt = Path.GetFileNameWithoutExtension(key);");
            sb.AppendLine("            if (BundledPrograms.TryGetValue(noExt, out factory)) return factory;");
            sb.AppendLine("            return null;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static string ResolveBasFileName(string name)");
            sb.AppendLine("        {");
            sb.AppendLine("            string raw = (name ?? string.Empty).Trim().Replace('\\\\', '/');");
            sb.AppendLine("            int colon = raw.IndexOf(':');");
            sb.AppendLine("            if (colon >= 0) raw = raw[(colon + 1)..];");
            sb.AppendLine("            string key = Path.GetFileName(raw).Trim();");
            sb.AppendLine("            if (BundledBasFiles.TryGetValue(key, out var mapped)) return mapped;");
            sb.AppendLine("            string noExt = Path.GetFileNameWithoutExtension(key);");
            sb.AppendLine("            if (BundledBasFiles.TryGetValue(noExt, out mapped)) return mapped;");
            sb.AppendLine("            return key;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static string ShowConsoleLauncherMenu(string defaultBasFile, string statusMessage)");
            sb.AppendLine("        {");
            sb.AppendLine("            while (true)");
            sb.AppendLine("            {");
            sb.AppendLine("                try { if (!Console.IsOutputRedirected) { Console.Clear(); Console.Title = \"" + EscapeCSharpString(projectName) + " — Program Launcher\"; } } catch { }");
            sb.AppendLine("                Console.WriteLine(\"==========================================================\");");
            sb.AppendLine($"                Console.WriteLine(\"  {EscapeCSharpString(projectName)} — RetroQB Program Launcher\");");
            sb.AppendLine("                Console.WriteLine(\"==========================================================\");");
            sb.AppendLine("                if (!string.IsNullOrWhiteSpace(statusMessage))");
            sb.AppendLine("                {");
            sb.AppendLine("                    Console.WriteLine($\"  [{statusMessage}]\");");
            sb.AppendLine("                    Console.WriteLine();");
            sb.AppendLine("                }");
            sb.AppendLine("                for (int i = 0; i < BundledBasOrder.Length; i++)");
            sb.AppendLine("                {");
            sb.AppendLine("                    string fn = BundledBasOrder[i];");
            sb.AppendLine("                    bool isSetup = Path.GetFileNameWithoutExtension(fn).Equals(\"SETUP\", StringComparison.OrdinalIgnoreCase);");
            sb.AppendLine("                    bool isDefault = fn.Equals(defaultBasFile, StringComparison.OrdinalIgnoreCase);");
            sb.AppendLine("                    string tag = isSetup ? \" (setup)\" : (isDefault ? \" (default)\" : string.Empty);");
            sb.AppendLine("                    Console.WriteLine($\"  {i + 1,2}. {fn}{tag}\");");
            sb.AppendLine("                }");
            sb.AppendLine("                Console.WriteLine(\"   0. Exit\");");
            sb.AppendLine("                Console.WriteLine();");
            sb.AppendLine("                Console.Write($\"Select program [1-{BundledBasOrder.Length}, 0=Exit]: \");");
            sb.AppendLine("                string input = Console.ReadLine();");
            sb.AppendLine("                if (input == null) return null;");
            sb.AppendLine("                input = input.Trim();");
            sb.AppendLine("                if (input == \"0\" || input.Equals(\"q\", StringComparison.OrdinalIgnoreCase) || input.Equals(\"x\", StringComparison.OrdinalIgnoreCase) || input.Equals(\"exit\", StringComparison.OrdinalIgnoreCase))");
            sb.AppendLine("                    return null;");
            sb.AppendLine("                if (int.TryParse(input, out int choice) && choice >= 1 && choice <= BundledBasOrder.Length)");
            sb.AppendLine("                    return BundledBasOrder[choice - 1];");
            sb.AppendLine("                if (!string.IsNullOrEmpty(input))");
            sb.AppendLine("                {");
            sb.AppendLine("                    string resolved = ResolveBasFileName(input);");
            sb.AppendLine("                    if (BundledBasFiles.TryGetValue(resolved, out var mapped))");
            sb.AppendLine("                        return mapped;");
            sb.AppendLine("                }");
            sb.AppendLine("                statusMessage = $\"Invalid selection '{input}'. Enter 1-{BundledBasOrder.Length} or 0 to exit.\";");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static async Task<(int ExitCode, string StatusMessage)> RunProgramOnHostAsync(StandaloneQBasicHost host, string targetBas, bool returnToLauncher, CancellationToken ct)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (!host.TryResolveBasProgram(targetBas, out string resolvedName, out string sourceText))");
            sb.AppendLine("            {");
            sb.AppendLine("                string missing = $\"Unknown or missing program '{targetBas}'.\";");
            sb.AppendLine("                Console.Error.WriteLine(missing);");
            sb.AppendLine("                return (1, missing);");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            host.SetActiveProgramName(resolvedName);");
            sb.AppendLine("            var program = QBasicParser.Parse(sourceText, resolvedName, new VfsBasSourceResolver(host.FileSystem));");
            sb.AppendLine("            var interpreter = new QBasicInterpreter(program, host);");
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine("                await interpreter.RunAsync(ct);");
            sb.AppendLine("                host.FlushRedirectedOutputIfNeeded();");
            sb.AppendLine("                host.SyncFilesToDisk();");
            sb.AppendLine("                if (interpreter.Status == ExecutionStatus.Error && !string.IsNullOrEmpty(interpreter.ErrorMessage))");
            sb.AppendLine("                {");
            sb.AppendLine("                    Console.Error.WriteLine(interpreter.ErrorMessage);");
            sb.AppendLine("                    if (host.IsWindowActive && !ct.IsCancellationRequested) host.WaitForWindowClosePrompt(\"Runtime Error\", returnToLauncher);");
            sb.AppendLine("                    return (1, $\"{resolvedName}: {interpreter.ErrorMessage}\");");
            sb.AppendLine("                }");
            sb.AppendLine("                if (host.IsWindowActive && !ct.IsCancellationRequested)");
            sb.AppendLine("                {");
            sb.AppendLine("                    host.WaitForWindowClosePrompt(\"Finished\", returnToLauncher);");
            sb.AppendLine("                }");
            sb.AppendLine("                return (0, $\"Last run: {resolvedName} finished.\");");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (OperationCanceledException)");
            sb.AppendLine("            {");
            sb.AppendLine("                host.SyncFilesToDisk();");
            sb.AppendLine("                return (0, $\"Last run: {resolvedName} stopped.\");");
            sb.AppendLine("            }");
            sb.AppendLine("            finally");
            sb.AppendLine("            {");
            sb.AppendLine("                try { if (!Console.IsOutputRedirected) Console.ResetColor(); } catch { }");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        static async Task<int> Main(string[] args)");
            sb.AppendLine("        {");
            sb.AppendLine("            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }");
            sb.AppendLine("#if DESKTOP_WINDOW_DEFAULT");
            sb.AppendLine("            bool forceWindow = true;");
            sb.AppendLine("#else");
            sb.AppendLine("            bool forceWindow = false;");
            sb.AppendLine("#endif");
            sb.AppendLine("            bool forceAnsi = false;");
            sb.AppendLine($"            bool scanlines = {defaultScanlinesLiteral};");
            sb.AppendLine("            bool useTranspiled = false;");
            sb.AppendLine($"            CpuProfileId cpuProfile = {defaultCpuLiteral};");
            sb.AppendLine("            string requestedProgram = null;");
            sb.AppendLine();
            sb.AppendLine("            for (int i = 0; i < args.Length; i++)");
            sb.AppendLine("            {");
            sb.AppendLine("                string a = args[i];");
            sb.AppendLine("                if (a == \"--list\" || a == \"-l\")");
            sb.AppendLine("                {");
            sb.AppendLine("                    Console.WriteLine(\"Bundled QBasic programs:\");");
            foreach (var p in programs)
            {
                string tag = p.ClassName.Equals(primaryClassName, StringComparison.OrdinalIgnoreCase) ? " (default)" : "";
                sb.AppendLine($"                    Console.WriteLine(\"  - {EscapeCSharpString(p.FileName)}{tag}\");");
            }
            sb.AppendLine("                    return 0;");
            sb.AppendLine("                }");
            sb.AppendLine("                else if (a == \"--help\" || a == \"-h\")");
            sb.AppendLine("                {");
            sb.AppendLine($"                    Console.WriteLine(\"{EscapeCSharpString(projectName)} — RetroQB Standalone .NET 8 App\");");
            sb.AppendLine($"                    Console.WriteLine(\"Default CPU Speed: {EscapeCSharpString(cfg.ActiveCpu.Name)}\");");
            sb.AppendLine("                    Console.WriteLine(\"Usage: [program.bas] [--window] [--ansi] [--scanlines|--no-scanlines] [--cpu <profile>] [--list] [--transpiled]\");");
            sb.AppendLine("                    Console.WriteLine(\"  [program.bas] Directly launch a bundled program (omit to open the launcher when multiple .BAS files are bundled)\");");
            sb.AppendLine("                    Console.WriteLine(\"  --window       Always open the native Windows CRT graphics window (even in SCREEN 0 text mode)\");");
            sb.AppendLine("                    Console.WriteLine(\"  --ansi         Render graphics inside the terminal using 24-bit ANSI half-blocks\");");
            sb.AppendLine("                    Console.WriteLine(\"  --scanlines    Enable CRT scanlines in the native window (toggle live with F12; F11 = fullscreen)\");");
            sb.AppendLine("                    Console.WriteLine(\"  --no-scanlines Disable CRT scanlines in the native window\");");
            sb.AppendLine("                    Console.WriteLine(\"  --cpu <id>     CPU speed: 8088, 286, 386, 486, p133, p233, p450, p3-733, p3-1000, p3-1400, turbo\");");
            sb.AppendLine("                    Console.WriteLine(\"  --list         List all bundled QBasic programs\");");
            sb.AppendLine("                    Console.WriteLine(\"  --transpiled   Run transpiled C# QBasicProgramBase classes directly (text-only fallback)\");");
            sb.AppendLine("                    return 0;");
            sb.AppendLine("                }");
            sb.AppendLine("                else if (a == \"--window\" || a == \"-w\") forceWindow = true;");
            sb.AppendLine("                else if (a == \"--ansi\") { forceAnsi = true; forceWindow = false; }");
            sb.AppendLine("                else if (a == \"--scanlines\") scanlines = true;");
            sb.AppendLine("                else if (a == \"--no-scanlines\") scanlines = false;");
            sb.AppendLine("                else if (a == \"--transpiled\") useTranspiled = true;");
            sb.AppendLine("                else if (a == \"--cpu\" && i + 1 < args.Length) cpuProfile = ParseCpuProfile(args[++i]);");
            sb.AppendLine("                else if (!a.StartsWith(\"-\")) requestedProgram = a;");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine($"            string defaultBas = \"{EscapeCSharpString(primaryFileName)}\";");
            sb.AppendLine("            if (useTranspiled)");
            sb.AppendLine("            {");
            sb.AppendLine("                if (requestedProgram == null && BundledBasOrder.Length > 1)");
            sb.AppendLine("                {");
            sb.AppendLine("                    string status = null;");
            sb.AppendLine("                    while (true)");
            sb.AppendLine("                    {");
            sb.AppendLine("                        string picked = ShowConsoleLauncherMenu(defaultBas, status);");
            sb.AppendLine("                        if (picked == null) return 0;");
            sb.AppendLine("                        int rc = RunTranspiled(new[] { picked });");
            sb.AppendLine("                        status = rc == 0 ? $\"Last run: {picked} finished.\" : $\"Last run: {picked} exited with code {rc}.\";");
            sb.AppendLine("                        if (!Console.IsInputRedirected)");
            sb.AppendLine("                        {");
            sb.AppendLine("                            Console.WriteLine();");
            sb.AppendLine("                            Console.Write(\"Press Enter to return to launcher...\");");
            sb.AppendLine("                            Console.ReadLine();");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            sb.AppendLine("                return RunTranspiled(requestedProgram != null ? new[] { requestedProgram } : Array.Empty<string>());");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            CancellationTokenSource activeRunCts = null;");
            sb.AppendLine("            Console.CancelKeyPress += (_, e) =>");
            sb.AppendLine("            {");
            sb.AppendLine("                var running = activeRunCts;");
            sb.AppendLine("                if (running != null)");
            sb.AppendLine("                {");
            sb.AppendLine("                    e.Cancel = true;");
            sb.AppendLine("                    try { running.Cancel(); } catch { }");
            sb.AppendLine("                }");
            sb.AppendLine("            };");
            sb.AppendLine();
            sb.AppendLine("            // Multi-program packages open a launcher first (returning to it after each program ends)");
            sb.AppendLine("            if (requestedProgram == null && BundledBasOrder.Length > 1)");
            sb.AppendLine("            {");
            sb.AppendLine("                if (forceWindow && OperatingSystem.IsWindows())");
            sb.AppendLine("                {");
            sb.AppendLine("                    using var initCts = new CancellationTokenSource();");
            sb.AppendLine($"                    using var host = new StandaloneQBasicHost(\"{EscapeCSharpString(projectName)} — RetroQB\", \"{EscapeCSharpString(initialDosDir)}\", forceWindow: true, forceAnsi: false, scanlines, cpuProfile, initCts);");
            sb.AppendLine("                    ApplyExportedConfig(host, cpuProfile, scanlines);");
            sb.AppendLine("                    string status = null;");
            sb.AppendLine("                    while (!host.IsWindowClosed)");
            sb.AppendLine("                    {");
            sb.AppendLine($"                        string picked = host.ShowCrtLauncherMenu(\"{EscapeCSharpString(projectName)}\", BundledBasOrder, defaultBas, status);");
            sb.AppendLine("                        if (picked == null || host.IsWindowClosed) break;");
            sb.AppendLine();
            sb.AppendLine($"                        host.ResetForNextProgram(\"{EscapeCSharpString(initialDosDir)}\");");
            sb.AppendLine("                        using var runCts = new CancellationTokenSource();");
            sb.AppendLine("                        host.ReplaceSessionCancellationSource(runCts);");
            sb.AppendLine("                        activeRunCts = runCts;");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            sb.AppendLine("                            var (_, msg) = await RunProgramOnHostAsync(host, picked, returnToLauncher: true, runCts.Token);");
            sb.AppendLine("                            status = msg;");
            sb.AppendLine("                        }");
            sb.AppendLine("                        finally");
            sb.AppendLine("                        {");
            sb.AppendLine("                            activeRunCts = null;");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
            sb.AppendLine("                    return 0;");
            sb.AppendLine("                }");
            sb.AppendLine("                else");
            sb.AppendLine("                {");
            sb.AppendLine("                    string status = null;");
            sb.AppendLine("                    while (true)");
            sb.AppendLine("                    {");
            sb.AppendLine("                        string picked = ShowConsoleLauncherMenu(defaultBas, status);");
            sb.AppendLine("                        if (picked == null) return 0;");
            sb.AppendLine();
            sb.AppendLine("                        using var runCts = new CancellationTokenSource();");
            sb.AppendLine("                        activeRunCts = runCts;");
            sb.AppendLine("                        bool hadWindow = false;");
            sb.AppendLine("                        try");
            sb.AppendLine("                        {");
            sb.AppendLine($"                            using var host = new StandaloneQBasicHost(\"{EscapeCSharpString(projectName)} — RetroQB\", \"{EscapeCSharpString(initialDosDir)}\", forceWindow: false, forceAnsi, scanlines, cpuProfile, runCts);");
            sb.AppendLine("                            ApplyExportedConfig(host, cpuProfile, scanlines);");
            sb.AppendLine("                            var (_, msg) = await RunProgramOnHostAsync(host, picked, returnToLauncher: true, runCts.Token);");
            sb.AppendLine("                            hadWindow = host.IsWindowActive || host.IsWindowClosed;");
            sb.AppendLine("                            status = msg;");
            sb.AppendLine("                        }");
            sb.AppendLine("                        finally");
            sb.AppendLine("                        {");
            sb.AppendLine("                            activeRunCts = null;");
            sb.AppendLine("                        }");
            sb.AppendLine();
            sb.AppendLine("                        if (!hadWindow && !Console.IsInputRedirected)");
            sb.AppendLine("                        {");
            sb.AppendLine("                            Console.WriteLine();");
            sb.AppendLine("                            Console.Write(\"Press Enter to return to launcher...\");");
            sb.AppendLine("                            Console.ReadLine();");
            sb.AppendLine("                        }");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine("            string targetBas = ResolveBasFileName(requestedProgram ?? defaultBas);");
            sb.AppendLine("            using var singleCts = new CancellationTokenSource();");
            sb.AppendLine("            activeRunCts = singleCts;");
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine($"                using var host = new StandaloneQBasicHost(\"{EscapeCSharpString(projectName)} — RetroQB\", \"{EscapeCSharpString(initialDosDir)}\", forceWindow, forceAnsi, scanlines, cpuProfile, singleCts);");
            sb.AppendLine("                ApplyExportedConfig(host, cpuProfile, scanlines);");
            sb.AppendLine("                var (exitCode, _) = await RunProgramOnHostAsync(host, targetBas, returnToLauncher: false, singleCts.Token);");
            sb.AppendLine("                return exitCode;");
            sb.AppendLine("            }");
            sb.AppendLine("            finally");
            sb.AppendLine("            {");
            sb.AppendLine("                activeRunCts = null;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static void ApplyExportedConfig(StandaloneQBasicHost host, CpuProfileId cpuProfile, bool scanlines)");
            sb.AppendLine("        {");
            sb.AppendLine("            host.Config.CpuProfileId = cpuProfile;");
            sb.AppendLine($"            host.Config.MonitorProfileId = {defaultMonitorLiteral};");
            sb.AppendLine($"            host.Config.SpeedMultiplier = {defaultSpeedMultLiteral};");
            sb.AppendLine($"            host.Config.AuthenticSleepTiming = {defaultAuthSleepLiteral};");
            sb.AppendLine("            host.Config.CrtScanlines = scanlines;");
            sb.AppendLine($"            host.Config.PcSpeakerEnabled = {defaultSpkEnabledLiteral};");
            sb.AppendLine($"            host.Config.PcSpeakerVolume = {defaultSpkVolLiteral};");
            sb.AppendLine($"            host.Config.SoundCardEnabled = {defaultSndEnabledLiteral};");
            sb.AppendLine($"            host.Config.SoundCardVolume = {defaultSndVolLiteral};");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static int RunTranspiled(string[] args)");
            sb.AppendLine("        {");
            sb.AppendLine($"            try {{ Console.Title = \"{EscapeCSharpString(projectName)} — Transpiled by csharpBasInt\"; }} catch {{ }}");
            sb.AppendLine($"            string nextTarget = args.Length > 0 ? args[0] : \"{primaryClassName}\";");
            sb.AppendLine("            while (!string.IsNullOrWhiteSpace(nextTarget))");
            sb.AppendLine("            {");
            sb.AppendLine("                var factory = ResolveProgram(nextTarget);");
            sb.AppendLine("                if (factory == null)");
            sb.AppendLine("                {");
            sb.AppendLine("                    Console.Error.WriteLine($\"Unknown or missing program '{nextTarget}'. Run with --list to see bundled programs.\");");
            sb.AppendLine("                    return 1;");
            sb.AppendLine("                }");
            sb.AppendLine("                var app = factory();");
            sb.AppendLine("                app.ProgramLauncher = target => { throw new QBasicRunProgramException(target); };");
            sb.AppendLine("                try");
            sb.AppendLine("                {");
            sb.AppendLine("                    app.Run();");
            sb.AppendLine("                    nextTarget = null;");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (QBasicRunProgramException runEx)");
            sb.AppendLine("                {");
            sb.AppendLine("                    nextTarget = runEx.TargetProgram;");
            sb.AppendLine("                }");
            sb.AppendLine("                catch (QBasicProgramEndedException)");
            sb.AppendLine("                {");
            sb.AppendLine("                    nextTarget = null;");
            sb.AppendLine("                }");
            sb.AppendLine("                finally");
            sb.AppendLine("                {");
            sb.AppendLine("                    app.CloseAllOpenFiles();");
            sb.AppendLine("                    try { if (!Console.IsOutputRedirected) Console.ResetColor(); } catch { }");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine("            return 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static CpuProfileId ParseCpuProfile(string raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch");
            sb.AppendLine("        {");
            sb.AppendLine("            \"8088\" or \"xt\" => CpuProfileId.IbmPcXt8088,");
            sb.AppendLine("            \"286\" or \"at\" => CpuProfileId.IbmPcAt80286,");
            sb.AppendLine("            \"386\" => CpuProfileId.Intel386Dx33,");
            sb.AppendLine("            \"486\" => CpuProfileId.Intel486Dx266,");
            sb.AppendLine("            \"p133\" or \"pentium\" => CpuProfileId.Pentium133,");
            sb.AppendLine("            \"p233\" => CpuProfileId.PentiumII233,");
            sb.AppendLine("            \"p450\" => CpuProfileId.PentiumII450,");
            sb.AppendLine("            \"p3-733\" => CpuProfileId.PentiumIII733,");
            sb.AppendLine("            \"p3-1000\" => CpuProfileId.PentiumIII1000,");
            sb.AppendLine("            \"p3-1400\" => CpuProfileId.PentiumIII1400,");
            sb.AppendLine("            \"turbo\" or \"unlimited\" => CpuProfileId.ModernTurbo,");
            sb.AppendLine($"            _ => {defaultCpuLiteral}");
            sb.AppendLine("        };");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string GenerateReadme(string projectName, string packageName, string primaryFileName, IReadOnlyList<(string ClassName, string FileName)> programs, SystemConfig initialConfig = null)
        {
            var cfg = initialConfig ?? new SystemConfig();
            var sb = new StringBuilder();
            sb.AppendLine($"# {packageName} (.NET 8 Console & Windows Desktop App)");
            sb.AppendLine();
            sb.AppendLine($"Generated automatically by **RetroQB (csharpBasInt)** from `{packageName}`.");
            sb.AppendLine();
            sb.AppendLine($"- **Default CPU Speed (from web UI at export time):** `{cfg.ActiveCpu.Name}`");
            sb.AppendLine();
            sb.AppendLine("Supports **all QBasic/QuickBASIC screen modes** (`SCREEN 0` text, CGA/EGA `SCREEN 1/2/7/8/9`, VGA `SCREEN 11/12` 640×480, `SCREEN 13` 320×200 256-color), `BLOAD`/`BSAVE`, `GET`/`PUT`, `DRAW`, `PALETTE`, `PCOPY`, `POKE`/`OUT`, `CALL ABSOLUTE`, `INTERRUPT` (including Mouse `INT 33h`), MS-DOS `SHELL`, multi-module `$INCLUDE`, and `RUN`/`CHAIN` between bundled `.BAS` programs.");
            sb.AppendLine();
            if (programs.Count > 1)
            {
                sb.AppendLine("## Multi-Program Launcher");
                sb.AppendLine();
                sb.AppendLine("Because this package contains multiple `.BAS` programs, launching the Console or Desktop app with no arguments opens a **program launcher** first (so you can run prerequisites like `SETUP.BAS` before the main program). After any program finishes, control returns to the launcher with an **Exit** option. Any files created or updated during a run are automatically saved to `drives/` and immediately available to the next program you launch.");
                sb.AppendLine();
                sb.AppendLine("- **Console launcher**: Enter a number (`1`–`" + programs.Count + "`) or `0` to exit.");
                sb.AppendLine("- **Desktop CRT window launcher**: Use **↑/↓**, **Enter**, **1–9**, or **click** a program with the mouse (`0` / `Esc` / `Q` / `X` to exit).");
                sb.AppendLine();
            }
            sb.AppendLine("## Quick Build (Windows Batch Files)");
            sb.AppendLine();
            sb.AppendLine("Requires [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (no NuGet downloads required — builds 100% offline).");
            sb.AppendLine();
            sb.AppendLine("- **`build-console.bat`** — Immediately creates a Release **Console App** build (`bin\\Release\\net8.0\\" + projectName + ".exe`). Text apps run right in the Console; any graphical `SCREEN 1–13` mode automatically opens a pixel-perfect 4:3 Windows CRT window (or renders ANSI true-color half-blocks on Linux/macOS / `--ansi`).");
            sb.AppendLine("- **`build-desktop.bat`** — Immediately creates a Release **Windows Desktop App** build (`Desktop\\bin\\Release\\net8.0\\" + projectName + ".Desktop.exe`) that launches straight into the native 4:3 CRT window with no console window behind it.");
            sb.AppendLine();
            sb.AppendLine("## Visual Studio");
            sb.AppendLine();
            sb.AppendLine($"Open **`{projectName}.sln`** in Visual Studio 2022+ to build, debug, or run either:");
            sb.AppendLine($"- **`{projectName}`** — Console App (default startup project; auto-opens CRT graphics window for `SCREEN 1–13`)");
            sb.AppendLine($"- **`{projectName}.Desktop`** — Windows Desktop App (`WinExe`, launches directly in the native CRT window)");
            sb.AppendLine();
            sb.AppendLine("## CLI Usage");
            sb.AppendLine();
            sb.AppendLine("```bash");
            if (programs.Count > 1)
                sb.AppendLine($"dotnet run --project {projectName}.csproj                  # Open multi-program launcher");
            else
                sb.AppendLine($"dotnet run --project {projectName}.csproj                  # Launch {primaryFileName}");
            sb.AppendLine($"dotnet run --project {projectName}.csproj -- --window      # Force native Windows CRT window");
            sb.AppendLine($"dotnet run --project {projectName}.csproj -- --ansi        # Force 24-bit ANSI terminal graphics");
            sb.AppendLine($"dotnet run --project {projectName}.csproj -- --cpu turbo   # Run at unlimited host speed");
            if (programs.Count > 1)
            {
                sb.AppendLine($"dotnet run --project {projectName}.csproj -- --list        # List all bundled QBasic programs");
                var setup = programs.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p.FileName).Equals("SETUP", StringComparison.OrdinalIgnoreCase));
                string alt = !string.IsNullOrEmpty(setup.FileName) ? Path.GetFileNameWithoutExtension(setup.FileName) : Path.GetFileNameWithoutExtension(programs[0].FileName);
                sb.AppendLine($"dotnet run --project {projectName}.csproj -- {alt,-13} # Launch {alt}.BAS directly (skip launcher)");
            }
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("## CRT Window Shortcuts (Windows)");
            sb.AppendLine("- **F11**: Toggle borderless fullscreen");
            sb.AppendLine("- **F12**: Toggle CRT scanlines");
            sb.AppendLine("- **Alt + Numpad/Digits (`0–255`)**: Enter CP437 characters (e.g. `Alt+244` = `CHR$(244)`)");
            sb.AppendLine();
            sb.AppendLine("## Bundled Programs");
            foreach (var p in programs)
            {
                string note = p.FileName.Equals(primaryFileName, StringComparison.OrdinalIgnoreCase) ? " *(default entry point)*" : "";
                sb.AppendLine($"- `{p.ClassName}.cs` — transpiled from `{p.FileName}`{note}");
            }
            sb.AppendLine();
            sb.AppendLine("## Contents");
            sb.AppendLine($"- `{projectName}.sln` — Visual Studio Solution (Console + Windows Desktop)");
            sb.AppendLine($"- `{projectName}.csproj` / `Desktop/{projectName}.Desktop.csproj` — Project files");
            sb.AppendLine("- `build-console.bat` / `build-desktop.bat` — One-click Windows build scripts");
            sb.AppendLine("- `Program.cs`, `StandaloneQBasicHost.cs`, `NativeWin32CrtWindow.cs`, `ConsoleRenderer.cs` — Standalone Virtual PC host, multi-program launcher, Win32 CRT display/keyboard/mouse/audio, and ANSI console fallback");
            sb.AppendLine("- `lib/` — Bundled RetroQB .NET 8 Virtual PC runtime libraries");
            sb.AppendLine("- `QBasicProgramBase.cs` — Base class for transpiled `.cs` files (runnable directly via `--transpiled`)");
            sb.AppendLine("- `source/` — Original `.BAS` and package files (`EmbeddedResource`)");
            sb.AppendLine("- `drives/` — Virtual DOS drive files and prerequisite artifacts (copied to output directory; changes written by QBasic persist back to `drives/`)");
            return sb.ToString();
        }

        private static string GenerateRuntimeBase() =>
@"using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace GeneratedQBasicApp
{
    public sealed class QBasicProgramEndedException : Exception { }
    public sealed class QBasicRunProgramException : Exception
    {
        public string TargetProgram { get; }
        public QBasicRunProgramException(string targetProgram) => TargetProgram = targetProgram ?? string.Empty;
    }

    /// <summary>
    /// Self-contained .NET 8.0 QBasic Console Runtime generated by csharpBasInt.
    /// </summary>
    public abstract class QBasicProgramBase
    {
        private readonly Dictionary<string, Dictionary<string, object>> _arrays = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Stream> _openFiles = new();
        private object[] _data = Array.Empty<object>();
        private Dictionary<string, int> _dataLabels = new(StringComparer.OrdinalIgnoreCase);
        private int _dataPtr = 0;
        private int _activePage = 0;
        private int _visualPage = 0;
        private Random _rng = new();
        private double _lastRnd = 0.5;
        private int _col = 1;

        public Func<string, bool> ProgramLauncher;
        public abstract void Run();
        public void CloseAllOpenFiles() => CLOSE();

        protected void INIT_DATA(object[] items, Dictionary<string, int> labels = null)
        {
            _data = items ?? Array.Empty<object>();
            _dataLabels = labels ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            _dataPtr = 0;
        }

        protected double READ_NUM()
        {
            if (_dataPtr >= _data.Length) throw new InvalidOperationException(""Out of DATA"");
            object item = _data[_dataPtr++];
            return item is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(item?.ToString());
        }

        protected string READ_STR()
        {
            if (_dataPtr >= _data.Length) throw new InvalidOperationException(""Out of DATA"");
            return _data[_dataPtr++]?.ToString() ?? string.Empty;
        }

        protected void RESTORE(string label = null)
        {
            if (!string.IsNullOrEmpty(label) && _dataLabels.TryGetValue(label, out int off))
                _dataPtr = off;
            else
                _dataPtr = 0;
        }

        protected void CLS()
        {
            try { Console.Clear(); } catch { }
            _col = 1;
        }

        protected void SCREEN(double mode, double colorSwitch = 0, double activePage = 0, double visualPage = 0)
        {
            _activePage = (int)activePage;
            _visualPage = (int)visualPage;
            CLS();
        }

        /// <summary>Simulates QBasic PCOPY sourcePage, destPage video memory page copy.</summary>
        protected void PCOPY(double sourcePage, double destPage)
        {
            // In multi-page EGA/VGA modes (e.g. SCREEN 7), copies off-screen VRAM page sourcePage to destPage.
        }

        protected void WIDTH(double cols, double rows = 25)
        {
            // Console resize is optional / platform dependent
        }

        protected void VIEW_PRINT(double top, double bottom) { }

        protected void COLOR(double? fg, double? bg = null)
        {
            if (fg.HasValue)
            {
                int idx = (((int)fg.Value % 16) + 16) % 16;
                Console.ForegroundColor = MapQBasicColor(idx);
            }
            if (bg.HasValue && bg.Value >= 0)
            {
                int idx = (((int)bg.Value % 8) + 8) % 8;
                Console.BackgroundColor = MapQBasicColor(idx);
            }
        }

        protected void LOCATE(double? row, double? col = null, double? cursorVisible = null)
        {
            try
            {
                int r = row.HasValue ? Math.Max(0, (int)Math.Round(row.Value, MidpointRounding.ToEven) - 1) : Console.CursorTop;
                int c = col.HasValue ? Math.Max(0, (int)Math.Round(col.Value, MidpointRounding.ToEven) - 1) : Console.CursorLeft;
                int maxW = Math.Max(1, Console.BufferWidth - 1);
                int maxH = Math.Max(1, Console.BufferHeight - 1);
                Console.SetCursorPosition(Math.Min(c, maxW), Math.Min(r, maxH));
                _col = c + 1;
                if (cursorVisible.HasValue) Console.CursorVisible = cursorVisible.Value != 0;
            }
            catch { }
        }

        protected void PRINT_VAL(object value)
        {
            string text;
            if (value is string s) text = s;
            else if (value is double d)
            {
                string raw = Math.Abs(d - Math.Truncate(d)) < 1e-10
                    ? ((long)Math.Truncate(d)).ToString(CultureInfo.InvariantCulture)
                    : d.ToString(""G7"", CultureInfo.InvariantCulture);
                text = d >= 0 ? $"" {raw} "" : $""{raw} "";
            }
            else text = value?.ToString() ?? string.Empty;

            Console.Write(text);
            _col += text.Length;
        }

        protected void PRINT_RAW(string text)
        {
            Console.Write(text);
            _col += text.Length;
        }

        protected void PRINT_ZONE()
        {
            int nextZone = (((_col - 1) / 14) + 1) * 14 + 1;
            int spaces = Math.Max(1, nextZone - _col);
            Console.Write(new string(' ', spaces));
            _col += spaces;
        }

        protected void PRINT_TAB(int column)
        {
            if (column > _col)
            {
                int spaces = column - _col;
                Console.Write(new string(' ', spaces));
                _col = column;
            }
        }

        protected void PRINT_LINE()
        {
            Console.WriteLine();
            _col = 1;
        }

        protected string INKEY_STR()
        {
            try
            {
                if (Console.KeyAvailable)
                {
                    var key = Console.ReadKey(intercept: true);
                    switch (key.Key)
                    {
                        case ConsoleKey.Enter: return ""\r"";
                        case ConsoleKey.Escape: return ""\x1B"";
                        case ConsoleKey.Backspace: return ""\b"";
                        case ConsoleKey.Tab: return ""\t"";
                        case ConsoleKey.UpArrow: return ""\0H"";
                        case ConsoleKey.DownArrow: return ""\0P"";
                        case ConsoleKey.LeftArrow: return ""\0K"";
                        case ConsoleKey.RightArrow: return ""\0M"";
                        case ConsoleKey.Home: return ""\0G"";
                        case ConsoleKey.End: return ""\0O"";
                        case ConsoleKey.PageUp: return ""\0I"";
                        case ConsoleKey.PageDown: return ""\0Q"";
                        case ConsoleKey.Delete: return ""\0S"";
                        case ConsoleKey.Insert: return ""\0R"";
                        case ConsoleKey.F1: return ""\0;"";
                        case ConsoleKey.F2: return ""\0<"";
                        case ConsoleKey.F3: return ""\0="";
                        case ConsoleKey.F4: return ""\0>"";
                        case ConsoleKey.F5: return ""\0?"";
                        case ConsoleKey.F6: return ""\0@"";
                        case ConsoleKey.F7: return ""\0A"";
                        case ConsoleKey.F8: return ""\0B"";
                        case ConsoleKey.F9: return ""\0C"";
                        case ConsoleKey.F10: return ""\0D"";
                    }
                    if (key.KeyChar != '\0') return key.KeyChar.ToString();
                }
                else
                {
                    Thread.Sleep(10);
                }
            }
            catch
            {
                Thread.Sleep(15);
            }
            return string.Empty;
        }

        protected string INPUT_STR(string prompt, bool showQuestionMark)
        {
            if (!string.IsNullOrEmpty(prompt)) Console.Write(prompt);
            if (showQuestionMark) Console.Write(""? "");
            string res = Console.ReadLine() ?? string.Empty;
            _col = 1;
            return res;
        }

        protected double INPUT_NUM(string prompt, bool showQuestionMark) => VAL(INPUT_STR(prompt, showQuestionMark));

        protected void SLEEP(double seconds)
        {
            if (seconds <= 0)
            {
                try { Console.ReadKey(true); } catch { }
                return;
            }
            int remaining = (int)(seconds * 1000);
            while (remaining > 0)
            {
                try
                {
                    if (Console.KeyAvailable)
                    {
                        Console.ReadKey(true);
                        break;
                    }
                }
                catch { }
                int chunk = Math.Min(40, remaining);
                Thread.Sleep(chunk);
                remaining -= chunk;
            }
        }

        protected void PLAY(string mml)
        {
            if (string.IsNullOrWhiteSpace(mml)) return;
            // Approximate MML duration in console mode (pauses & notes)
            string u = mml.ToUpperInvariant();
            if (u.Contains(""P8"")) { Thread.Sleep(180); return; }
            int noteCount = 0;
            foreach (char c in u) if (c >= 'A' && c <= 'G') noteCount++;
            Thread.Sleep(Math.Clamp(noteCount * 110, 120, 4000));
        }

        protected void SOUND(double freq, double ticks)
        {
            int ms = Math.Max(20, (int)(ticks * 1000.0 / 18.2));
            Thread.Sleep(ms);
        }

        protected void BEEP() => Console.Write('\a');

        protected void END_PROGRAM() => throw new QBasicProgramEndedException();

        protected bool IS_TRUE(object val) => val switch
        {
            bool b => b,
            double d => Math.Abs(d) > 1e-12,
            int i => i != 0,
            string s => !string.IsNullOrEmpty(s),
            _ => false
        };

        protected double VAL(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            s = s.TrimStart();
            var sb = new StringBuilder();
            bool dot = false;
            foreach (char c in s)
            {
                if (char.IsDigit(c) || ((c == '+' || c == '-') && sb.Length == 0)) sb.Append(c);
                else if (c == '.' && !dot) { dot = true; sb.Append(c); }
                else break;
            }
            return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        }

        protected string UCASE_STR(string s) => (s ?? string.Empty).ToUpperInvariant();
        protected string LCASE_STR(string s) => (s ?? string.Empty).ToLowerInvariant();
        protected double LEN(string s) => (s ?? string.Empty).Length;
        protected string LEFT_STR(string s, double n) => (s ?? string.Empty)[..Math.Clamp((int)n, 0, (s ?? string.Empty).Length)];
        protected string RIGHT_STR(string s, double n) { s ??= string.Empty; int k = Math.Clamp((int)n, 0, s.Length); return s.Substring(s.Length - k, k); }
        protected string MID_STR(string s, double start, double? len = null)
        {
            s ??= string.Empty;
            int idx = Math.Max(0, (int)start - 1);
            if (idx >= s.Length) return string.Empty;
            int count = len.HasValue ? Math.Clamp((int)len.Value, 0, s.Length - idx) : s.Length - idx;
            return s.Substring(idx, count);
        }
        protected string CHR_STR(double code) => ((char)(((int)code % 256 + 256) % 256)).ToString();
        protected double ASC(string s) => string.IsNullOrEmpty(s) ? 0 : s[0];
        protected string STR_STR(double n) => n >= 0 ? "" "" + n.ToString(CultureInfo.InvariantCulture) : n.ToString(CultureInfo.InvariantCulture);
        protected double INT(double n) => Math.Floor(n);
        protected double FIX(double n) => Math.Truncate(n);
        protected double ABS(double n) => Math.Abs(n);
        protected double SQR(double n) => Math.Sqrt(Math.Max(0, n));
        protected double SIN(double n) => Math.Sin(n);
        protected double COS(double n) => Math.Cos(n);
        protected double TAN(double n) => Math.Tan(n);
        protected double ATN(double n) => Math.Atan(n);
        protected double LOG(double n) => Math.Log(Math.Max(1e-300, n));
        protected double EXP(double n) => Math.Exp(n);
        protected double SGN(double n) => Math.Sign(n);
        protected double CINT(double n) => Math.Round(n, MidpointRounding.ToEven);
        protected double CLNG(double n) => Math.Round(n, MidpointRounding.ToEven);
        protected double CSNG(double n) => (float)n;
        protected double CDBL(double n) => n;
        protected double RND(double arg = 1)
        {
            if (arg < 0)
            {
                _rng = new Random(BitConverter.SingleToInt32Bits((float)arg));
                _lastRnd = _rng.NextDouble();
            }
            else if (arg > 0)
            {
                _lastRnd = _rng.NextDouble();
            }
            return _lastRnd;
        }
        protected void RANDOMIZE(double? seed)
        {
            if (seed.HasValue)
            {
                uint floatBits = BitConverter.SingleToUInt32Bits((float)seed.Value);
                uint rawBits = (uint)(BitConverter.DoubleToInt64Bits(seed.Value) & 0xFFFFFFFFL);
                uint currentMix = ((uint)_rng.Next() << 1) ^ (uint)(Environment.TickCount64 & 0xFFFFFFFFL);
                _rng = new Random(unchecked((int)(floatBits ^ (rawBits * 0x9E3779B9u) ^ currentMix)));
            }
            else
            {
                _rng = new Random();
            }
        }
        protected double TIMER() => DateTime.Now.TimeOfDay.TotalSeconds;
        protected string DATE_STR() => DateTime.Now.ToString(""MM-dd-yyyy"", CultureInfo.InvariantCulture);
        protected string TIME_STR() => DateTime.Now.ToString(""HH:mm:ss"", CultureInfo.InvariantCulture);
        protected string COMMAND_STR() => Environment.CommandLine;
        protected string ENVIRON_STR(object key) => key is string s ? (Environment.GetEnvironmentVariable(s) ?? string.Empty) : string.Empty;
        protected string LTRIM_STR(string s) => (s ?? string.Empty).TrimStart(' ');
        protected string RTRIM_STR(string s) => (s ?? string.Empty).TrimEnd(' ');
        protected string SPACE_STR(double n) => new string(' ', Math.Max(0, (int)n));
        protected string STRING_STR(double count, object ch)
        {
            int n = Math.Max(0, (int)count);
            char c = ch is string s && s.Length > 0 ? s[0] : (ch is IConvertible cv ? (char)((Convert.ToInt32(cv) % 256 + 256) % 256) : ' ');
            return new string(c, n);
        }
        protected string HEX_STR(double n) => ((long)Math.Truncate(n)).ToString(""X"", CultureInfo.InvariantCulture);
        protected string OCT_STR(double n) => Convert.ToString((long)Math.Truncate(n), 8);
        protected double INSTR(double startOrText, string text, string needle = null)
        {
            int start = 1;
            string hay = text ?? string.Empty;
            string find = needle ?? string.Empty;
            if (needle != null) start = Math.Max(1, (int)startOrText);
            int idx = hay.IndexOf(find, Math.Min(hay.Length, start - 1), StringComparison.Ordinal);
            return idx >= 0 ? idx + 1 : 0;
        }
        protected double INSTR(string hay, string needle)
        {
            if (string.IsNullOrEmpty(needle)) return 1;
            int idx = (hay ?? string.Empty).IndexOf(needle, StringComparison.Ordinal);
            return idx >= 0 ? idx + 1 : 0;
        }
        protected string SPC(double n) => new string(' ', Math.Max(0, (int)n));
        protected string TAB(double n) => new string(' ', Math.Max(0, (int)n - _col));
        protected double CSRLIN() { try { return Console.CursorTop + 1; } catch { return 1; } }
        protected double POS(double dummy = 0) { try { return Console.CursorLeft + 1; } catch { return _col; } }
        protected double SCREEN_CELL(double row, double col, double colorFlag = 0) => 32;
        protected double POINT(double x, double y) => 0;
        protected double PEEK(double addr) => 0;
        protected double VARSEG(object sym = null) => 0x5000;
        protected double VARPTR(object sym = null) => 0;
        protected string VARPTR_STR(object sym = null) => new string(new[] { (char)3, (char)0, (char)0 });
        protected double LBOUND(string arrayName, double dim = 1)
        {
            if (!_arrays.TryGetValue(arrayName ?? string.Empty, out var map) || map.Count == 0) return 0;
            int dIdx = Math.Max(0, (int)dim - 1);
            int? min = null;
            foreach (var k in map.Keys)
            {
                string keyPart = k.Split('.')[0];
                var parts = keyPart.Split(',');
                if (dIdx < parts.Length && int.TryParse(parts[dIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                    min = min.HasValue ? Math.Min(min.Value, v) : v;
            }
            return min ?? 0;
        }
        protected double UBOUND(string arrayName, double dim = 1)
        {
            if (!_arrays.TryGetValue(arrayName ?? string.Empty, out var map) || map.Count == 0) return 0;
            int dIdx = Math.Max(0, (int)dim - 1);
            int? max = null;
            foreach (var k in map.Keys)
            {
                string keyPart = k.Split('.')[0];
                var parts = keyPart.Split(',');
                if (dIdx < parts.Length && int.TryParse(parts[dIdx], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                    max = max.HasValue ? Math.Max(max.Value, v) : v;
            }
            return max ?? 0;
        }
        protected double ERR() => 0;
        protected double ERL() => 0;
        protected double FRE(object arg = null) => 65536;
        protected double EOF(double handle) => _openFiles.TryGetValue((int)handle, out var st) && st.Position >= st.Length ? -1 : 0;
        protected double LOF(double handle) => _openFiles.TryGetValue((int)handle, out var st) ? st.Length : 0;
        protected double LOC(double handle) => _openFiles.TryGetValue((int)handle, out var st) ? st.Position : 0;
        protected double FREEFILE() { int h = 1; while (_openFiles.ContainsKey(h)) h++; return h; }
        protected void WAIT(double port, double andMask, double xorMask = 0)
        {
            if ((int)port == 0x3DA && ((int)andMask & 8) != 0 && ((int)xorMask & 8) == 0) Thread.Sleep(14);
        }
        protected string INPUT_STR(double count)
        {
            var sb = new StringBuilder();
            int n = Math.Max(0, (int)count);
            for (int i = 0; i < n; i++)
            {
                try { sb.Append(Console.ReadKey(intercept: true).KeyChar); } catch { break; }
            }
            return sb.ToString();
        }
        protected string INPUT_STR(double count, double fileHandle)
        {
            int n = Math.Max(0, (int)count);
            if (!_openFiles.TryGetValue((int)fileHandle, out var st) || n == 0) return string.Empty;
            byte[] buf = new byte[n];
            int read = st.Read(buf, 0, n);
            var chars = new char[read];
            for (int i = 0; i < read; i++) chars[i] = (char)buf[i];
            return new string(chars);
        }
        protected void PSET(double x, double y, double? c = null) { }
        protected void PRESET(double x, double y, double? c = null) { }
        protected void LINE(double? x1, double? y1, double x2, double y2, double? c = null, string box = """") { }
        protected void CIRCLE(double x, double y, double r, double? c = null) { }
        protected void PAINT(double x, double y, double? fill = null, double? border = null) { }
        protected void DRAW(string macro) { }
        protected void GET_SPRITE(double x1, double y1, double x2, double y2, string arrayName) { }
        protected void PUT_SPRITE(double x, double y, string arrayName, string action = ""XOR"") { }
        protected void DEF_SEG(double? seg = null) { }
        protected void POKE(double addr, double val) { }
        protected void OUT(double port, double val) { }
        protected double INP(double port) => 0;
        protected double SETMEM(double delta) => 327680;
        protected double SADD(string s) => 0;
        protected double CVI(string s) => s != null && s.Length >= 2 ? BitConverter.ToInt16(new[] { (byte)s[0], (byte)s[1] }, 0) : 0;
        protected double CVL(string s) => s != null && s.Length >= 4 ? BitConverter.ToInt32(new[] { (byte)s[0], (byte)s[1], (byte)s[2], (byte)s[3] }, 0) : 0;
        protected double CVS(string s) => s != null && s.Length >= 4 ? BitConverter.ToSingle(new[] { (byte)s[0], (byte)s[1], (byte)s[2], (byte)s[3] }, 0) : 0;
        protected double CVD(string s) => s != null && s.Length >= 8 ? BitConverter.ToDouble(new[] { (byte)s[0], (byte)s[1], (byte)s[2], (byte)s[3], (byte)s[4], (byte)s[5], (byte)s[6], (byte)s[7] }, 0) : 0;
        protected string MKI_STR(double v) { var b = BitConverter.GetBytes((short)v); return new string(new[] { (char)b[0], (char)b[1] }); }
        protected string MKL_STR(double v) { var b = BitConverter.GetBytes((int)v); return new string(new[] { (char)b[0], (char)b[1], (char)b[2], (char)b[3] }); }
        protected string MKS_STR(double v) { var b = BitConverter.GetBytes((float)v); return new string(new[] { (char)b[0], (char)b[1], (char)b[2], (char)b[3] }); }
        protected string MKD_STR(double v) { var b = BitConverter.GetBytes(v); var c = new char[8]; for (int i = 0; i < 8; i++) c[i] = (char)b[i]; return new string(c); }
        protected void VIEW_SCREEN(double x1, double y1, double x2, double y2, bool screenCoords = true) { }
        protected void VIEW_SCREEN_RESET() { }
        protected void WINDOW_SCREEN(double x1, double y1, double x2, double y2, bool screenCoords = false) { }
        protected void WINDOW_RESET() { }
        protected void SEEK(double handle, double pos) { }
        protected void GET_FILE(double handle, double? pos, ref double target) { }
        protected void GET_FILE(double handle, double? pos, ref string target) { }
        protected void GET_FILE(double handle, double? pos, object target) { }
        protected void PUT_FILE(double handle, double? pos, object val) { }
        protected string MID_ASSIGN(string target, double start, double? len, string repl)
        {
            target ??= string.Empty;
            repl ??= string.Empty;
            int idx = Math.Max(0, (int)start - 1);
            int maxLen = len.HasValue ? Math.Max(0, (int)len.Value) : repl.Length;
            int count = Math.Min(Math.Min(maxLen, repl.Length), Math.Max(0, target.Length - idx));
            var chars = target.ToCharArray();
            for (int i = 0; i < count; i++) chars[idx + i] = repl[i];
            return new string(chars);
        }
        protected void INTERRUPT(double intNum, object inReg, object outReg) { }
        protected void INTERRUPTX(double intNum, object inReg, object outReg) { }
        protected void INT86OLD(double intNum, object inArr, object outArr) { }
        protected void INT86XOLD(double intNum, object inArr, object outArr) { }
        protected void ABSOLUTE(params object[] args) { }
        protected void BSAVE(string fileName, double offset, double length) { }
        protected void BLOAD(string fileName, double offset = 0) { }
        protected void RUN_PROGRAM(string fileName)
        {
            if (ProgramLauncher != null && !string.IsNullOrWhiteSpace(fileName))
                ProgramLauncher(fileName);
        }
        protected void SHELL(string cmd) { }

        private static string FormatArrayKey(object[] idx)
        {
            if (idx == null || idx.Length == 0) return ""0"";
            var parts = new string[idx.Length];
            for (int i = 0; i < idx.Length; i++)
            {
                object v = idx[i];
                if (v is IConvertible c && v is not string)
                    parts[i] = ((int)Math.Round(Convert.ToDouble(c, CultureInfo.InvariantCulture))).ToString(CultureInfo.InvariantCulture);
                else
                    parts[i] = v?.ToString() ?? ""0"";
            }
            return string.Join("","", parts);
        }

        protected void SET_ARRAY(string name, object val, params object[] idx)
        {
            if (!_arrays.TryGetValue(name, out var map)) _arrays[name] = map = new();
            map[FormatArrayKey(idx)] = val;
        }

        protected double GET_ARRAY_NUM(string name, params object[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = FormatArrayKey(idx);
                if (map.TryGetValue(k, out var val))
                    return val is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(val?.ToString());
            }
            return 0;
        }

        protected string GET_ARRAY_STR(string name, params object[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = FormatArrayKey(idx);
                if (map.TryGetValue(k, out var val))
                    return val?.ToString() ?? string.Empty;
            }
            return string.Empty;
        }

        protected void SET_ARRAY_FIELD(string name, string field, object val, params object[] idx)
        {
            if (!_arrays.TryGetValue(name, out var map)) _arrays[name] = map = new();
            string k = FormatArrayKey(idx) + ""."" + field;
            map[k] = val;
        }

        protected double GET_ARRAY_FIELD(string name, string field, params object[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = FormatArrayKey(idx) + ""."" + field;
                if (map.TryGetValue(k, out var val))
                    return val is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(val?.ToString());
            }
            return 0;
        }

        protected string GET_ARRAY_FIELD_STR(string name, string field, params object[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = FormatArrayKey(idx) + ""."" + field;
                if (map.TryGetValue(k, out var val))
                    return val?.ToString() ?? string.Empty;
            }
            return string.Empty;
        }

        protected T GET_ARRAY_UDT<T>(string name, params object[] idx) where T : new()
        {
            var inst = new T();
            if (!_arrays.TryGetValue(name, out var map)) return inst;
            string prefix = FormatArrayKey(idx) + ""."";
            foreach (var f in typeof(T).GetFields())
            {
                if (!map.TryGetValue(prefix + f.Name, out var val) || val == null) continue;
                try
                {
                    if (f.FieldType == typeof(string)) f.SetValue(inst, val.ToString() ?? string.Empty);
                    else if (f.FieldType == typeof(double)) f.SetValue(inst, val is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(val.ToString()));
                }
                catch { }
            }
            return inst;
        }

        protected void OPEN(string fileName, string mode, int handle)
        {
            FileMode fm = mode.ToUpperInvariant() switch
            {
                ""OUTPUT"" => FileMode.Create,
                ""APPEND"" => FileMode.Append,
                _ => FileMode.OpenOrCreate
            };
            _openFiles[handle] = File.Open(fileName, fm, FileAccess.ReadWrite);
        }

        protected void CLOSE(int? handle = null)
        {
            if (handle.HasValue && _openFiles.Remove(handle.Value, out var st)) st.Dispose();
            else { foreach (var s in _openFiles.Values) s.Dispose(); _openFiles.Clear(); }
        }

        private static ConsoleColor MapQBasicColor(int idx) => idx switch
        {
            0 => ConsoleColor.Black,
            1 => ConsoleColor.DarkBlue,
            2 => ConsoleColor.DarkGreen,
            3 => ConsoleColor.DarkCyan,
            4 => ConsoleColor.DarkRed,
            5 => ConsoleColor.DarkMagenta,
            6 => ConsoleColor.DarkYellow,
            7 => ConsoleColor.Gray,
            8 => ConsoleColor.DarkGray,
            9 => ConsoleColor.Blue,
            10 => ConsoleColor.Green,
            11 => ConsoleColor.Cyan,
            12 => ConsoleColor.Red,
            13 => ConsoleColor.Magenta,
            14 => ConsoleColor.Yellow,
            _ => ConsoleColor.White
        };
    }
}
";
    }
}
