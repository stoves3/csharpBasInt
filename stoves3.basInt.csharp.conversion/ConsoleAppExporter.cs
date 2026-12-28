using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    public sealed record ExportedProgramUnit(QBasicProgram Program, TranspileResult Transpiled);

    /// <summary>
    /// Exports a transpiled QBasic program (or an entire multi-program ZIP package) + self-contained
    /// .NET 8.0 Console Runtime + virtual drive dependencies / runtime-generated artifacts as a
    /// standalone, ready-to-compile .NET Console App (.zip archive or directory).
    /// </summary>
    public static class ConsoleAppExporter
    {
        public static byte[] ExportAsZip(QBasicProgram program, TranspileResult transpiled, VirtualFileSystem vfs = null)
        {
            var unit = new ExportedProgramUnit(program, transpiled);
            return ExportPackageAsZip(program?.Name, new[] { unit }, primaryProgram: unit, sourceZipBytes: null, vfs: vfs);
        }

        public static byte[] ExportPackageAsZip(
            string packageName,
            IReadOnlyList<ExportedProgramUnit> programs,
            ExportedProgramUnit primaryProgram = null,
            byte[] sourceZipBytes = null,
            VirtualFileSystem vfs = null)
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

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddTextEntry(zip, $"{projName}.csproj", GenerateCsproj(projName, sourceFiles.Keys.ToList()));
                AddTextEntry(zip, "Program.cs", GenerateEntryPoint(projName, primary.ClassName, resolved.Select(r => (r.ClassName, r.FileName)).ToList()));
                AddTextEntry(zip, "QBasicProgramBase.cs", GenerateRuntimeBase());
                AddTextEntry(zip, "README.md", GenerateReadme(projName, rawPkgName, primary.FileName, resolved.Select(r => (r.ClassName, r.FileName)).ToList()));

                foreach (var r in resolved)
                {
                    string code = r.Transpiled.CSharpCode ?? string.Empty;
                    if (!string.Equals(r.ClassName, r.Transpiled.ProgramClassName, StringComparison.Ordinal))
                    {
                        code = code.Replace($"public class {r.Transpiled.ProgramClassName} : QBasicProgramBase", $"public class {r.ClassName} : QBasicProgramBase");
                    }
                    AddTextEntry(zip, $"{r.ClassName}.cs", code);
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

        public static void ExportToDirectory(string outputDirectory, QBasicProgram program, TranspileResult transpiled, VirtualFileSystem vfs = null)
        {
            Directory.CreateDirectory(outputDirectory);
            byte[] zipBytes = ExportAsZip(program, transpiled, vfs);
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            zip.ExtractToDirectory(outputDirectory, overwriteFiles: true);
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
            sb.AppendLine("  </PropertyGroup>");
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

        private static string GenerateEntryPoint(string projectName, string primaryClassName, IReadOnlyList<(string ClassName, string FileName)> programs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using System.IO;");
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
                sb.AppendLine($"            [\"{EscapeXml(p.FileName)}\"] = () => new {p.ClassName}(),");
                if (!bare.Equals(p.FileName, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeXml(bare)}\"] = () => new {p.ClassName}(),");
                if (!p.ClassName.Equals(p.FileName, StringComparison.OrdinalIgnoreCase) && !p.ClassName.Equals(bare, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine($"            [\"{EscapeXml(p.ClassName)}\"] = () => new {p.ClassName}(),");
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
            sb.AppendLine("        static void Main(string[] args)");
            sb.AppendLine("        {");
            sb.AppendLine("            Console.OutputEncoding = System.Text.Encoding.UTF8;");
            sb.AppendLine($"            Console.Title = \"{EscapeXml(projectName)} — Transpiled by csharpBasInt\";");
            sb.AppendLine("            if (args.Length > 0 && (args[0] == \"--list\" || args[0] == \"-l\"))");
            sb.AppendLine("            {");
            sb.AppendLine("                Console.WriteLine(\"Bundled QBasic programs:\");");
            foreach (var p in programs)
            {
                string tag = p.ClassName.Equals(primaryClassName, StringComparison.OrdinalIgnoreCase) ? " (default)" : "";
                sb.AppendLine($"                Console.WriteLine(\"  - {p.FileName}{tag}\");");
            }
            sb.AppendLine("                return;");
            sb.AppendLine("            }");
            sb.AppendLine();
            sb.AppendLine($"            string nextTarget = args.Length > 0 ? args[0] : \"{primaryClassName}\";");
            sb.AppendLine("            while (!string.IsNullOrWhiteSpace(nextTarget))");
            sb.AppendLine("            {");
            sb.AppendLine("                var factory = ResolveProgram(nextTarget);");
            sb.AppendLine("                if (factory == null)");
            sb.AppendLine("                {");
            sb.AppendLine("                    Console.Error.WriteLine($\"Unknown or missing program '{nextTarget}'. Run with --list to see bundled programs.\");");
            sb.AppendLine("                    Environment.ExitCode = 1;");
            sb.AppendLine("                    break;");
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
            sb.AppendLine("                    Console.ResetColor();");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string GenerateReadme(string projectName, string packageName, string primaryFileName, IReadOnlyList<(string ClassName, string FileName)> programs)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# {packageName} (.NET Console App)");
            sb.AppendLine();
            sb.AppendLine($"Generated automatically by **csharpBasInt** from `{packageName}`.");
            sb.AppendLine();
            sb.AppendLine("## Build & Run");
            sb.AppendLine();
            sb.AppendLine("Requires [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).");
            sb.AppendLine();
            sb.AppendLine("```bash");
            sb.AppendLine($"dotnet run              # Launches default entry point ({primaryFileName})");
            if (programs.Count > 1)
            {
                sb.AppendLine("dotnet run -- --list    # Lists all bundled QBasic programs");
                var setup = programs.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p.FileName).Equals("SETUP", StringComparison.OrdinalIgnoreCase));
                string alt = !string.IsNullOrEmpty(setup.FileName) ? Path.GetFileNameWithoutExtension(setup.FileName) : Path.GetFileNameWithoutExtension(programs[0].FileName);
                sb.AppendLine($"dotnet run -- {alt,-9} # Launches {alt}.BAS (e.g. prerequisite setup)");
            }
            sb.AppendLine("```");
            sb.AppendLine();
            sb.AppendLine("## Bundled Programs");
            foreach (var p in programs)
            {
                string note = p.FileName.Equals(primaryFileName, StringComparison.OrdinalIgnoreCase) ? " *(default entry point)*" : "";
                sb.AppendLine($"- `{p.ClassName}.cs` — transpiled from `{p.FileName}`{note}");
            }
            sb.AppendLine();
            sb.AppendLine("## Contents");
            sb.AppendLine("- `QBasicProgramBase.cs` — Self-contained QBasic .NET console runtime");
            sb.AppendLine("- `Program.cs` — Console launcher supporting default start, `--list`, CLI selection, and `RUN`/`CHAIN` between bundled programs");
            sb.AppendLine($"- `source/` — Original source & package files (included as `EmbeddedResource` items in `{projectName}.csproj`)");
            sb.AppendLine("- `drives/` — Exported virtual DOS drive assets and runtime-generated config artifacts (copied to output directory on build)");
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
        protected double ERR() => 0;
        protected double ERL() => 0;
        protected double FRE(double arg) => 65536;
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

        protected void SET_ARRAY(string name, object val, params double[] idx)
        {
            if (!_arrays.TryGetValue(name, out var map)) _arrays[name] = map = new();
            map[string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture)))] = val;
        }

        protected double GET_ARRAY_NUM(string name, params double[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture)));
                if (map.TryGetValue(k, out var val))
                    return val is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(val?.ToString());
            }
            return 0;
        }

        protected string GET_ARRAY_STR(string name, params double[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture)));
                if (map.TryGetValue(k, out var val))
                    return val?.ToString() ?? string.Empty;
            }
            return string.Empty;
        }

        protected void SET_ARRAY_FIELD(string name, string field, object val, params double[] idx)
        {
            if (!_arrays.TryGetValue(name, out var map)) _arrays[name] = map = new();
            string k = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture))) + ""."" + field;
            map[k] = val;
        }

        protected double GET_ARRAY_FIELD(string name, string field, params double[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture))) + ""."" + field;
                if (map.TryGetValue(k, out var val))
                    return val is IConvertible c ? Convert.ToDouble(c, CultureInfo.InvariantCulture) : VAL(val?.ToString());
            }
            return 0;
        }

        protected string GET_ARRAY_FIELD_STR(string name, string field, params double[] idx)
        {
            if (_arrays.TryGetValue(name, out var map))
            {
                string k = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture))) + ""."" + field;
                if (map.TryGetValue(k, out var val))
                    return val?.ToString() ?? string.Empty;
            }
            return string.Empty;
        }

        protected T GET_ARRAY_UDT<T>(string name, params double[] idx) where T : new()
        {
            var inst = new T();
            if (!_arrays.TryGetValue(name, out var map)) return inst;
            string prefix = string.Join("","", Array.ConvertAll(idx, x => ((int)Math.Round(x)).ToString(CultureInfo.InvariantCulture))) + ""."";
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
