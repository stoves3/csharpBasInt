using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    /// <summary>Supplies companion source files (include files such as WETSPOT2.BI and sibling QuickBASIC modules) while parsing.</summary>
    public interface IBasSourceResolver
    {
        /// <summary>Reads an included file (e.g. <c>'$INCLUDE: 'WETSPOT2.BI'</c>); the path may be a DOS path of a machine that no longer exists, so implementations should fall back to the bare file name.</summary>
        bool TryReadText(string fileName, out string text);

        /// <summary>Lists other <c>.BAS</c> modules available next to the main program (name, source text).</summary>
        IEnumerable<(string Name, string Text)> EnumerateModules();
    }

    /// <summary>Resolves companions from the virtual DOS disk.</summary>
    public sealed class VfsBasSourceResolver : IBasSourceResolver
    {
        private readonly VirtualFileSystem _fs;
        public VfsBasSourceResolver(VirtualFileSystem fs) { _fs = fs; }

        public bool TryReadText(string fileName, out string text)
        {
            text = null;
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            if (_fs.TryGetFile(fileName, out var e) && e.Content != null) { text = Cp437.DecodeBasBytes(e.Content); return true; }
            string bare = fileName.Replace('/', '\\');
            bare = bare.Substring(bare.LastIndexOf('\\') + 1);
            if (_fs.TryGetFile(bare, out e) && e.Content != null) { text = Cp437.DecodeBasBytes(e.Content); return true; }
            return false;
        }

        public IEnumerable<(string Name, string Text)> EnumerateModules()
        {
            var list = new List<(string, string)>();
            foreach (var d in _fs.EnumerateDosEntries("*.BAS", 0))
            {
                if (_fs.TryGetFile(d.Name, out var e) && e.Content != null)
                    list.Add((e.FileName, Cp437.DecodeBasBytes(e.Content)));
            }
            return list;
        }
    }

    /// <summary>Simple in-memory resolver (uploaded file sets, tests).</summary>
    public sealed class DictionaryBasSourceResolver : IBasSourceResolver
    {
        private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
        public void Add(string name, string text) => _files[name] = text;
        public bool TryReadText(string fileName, out string text)
        {
            text = null;
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            string bare = fileName.Replace('/', '\\'); bare = bare.Substring(bare.LastIndexOf('\\') + 1);
            return _files.TryGetValue(bare, out text);
        }
        public IEnumerable<(string Name, string Text)> EnumerateModules() =>
            _files.Where(kv => kv.Key.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase)).Select(kv => (kv.Key, kv.Value));
    }

    /// <summary>
    /// Implements QuickBASIC multi-module build semantics for the interpreter: resolves <c>'$INCLUDE:</c> files
    /// and links sibling modules (the same set the QB "Make EXE"/.MAK list would link) into one combined program.
    /// Original main-module line numbers are preserved: included files and extra modules are appended after the main source.
    /// </summary>
    public static class QBasicModuleLinker
    {
        private static readonly Regex MetaRx = new(@"^\s*(?:'|REM\b)\s*\$(?<dir>INCLUDE|DYNAMIC|STATIC)\s*(?::\s*'(?<arg>[^']*)')?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static IEnumerable<string> FindIncludes(string text)
        {
            foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var m = MetaRx.Match(line);
                if (m.Success && m.Groups["dir"].Value.Equals("INCLUDE", StringComparison.OrdinalIgnoreCase) && m.Groups["arg"].Success)
                    yield return m.Groups["arg"].Value.Trim();
            }
        }

        private static bool IsBuiltInInclude(string f) =>
            f.EndsWith("QB.BI", StringComparison.OrdinalIgnoreCase) || f.EndsWith("QBX.BI", StringComparison.OrdinalIgnoreCase);

        private static string Bare(string f) { f = f.Replace('/', '\\'); return f.Substring(f.LastIndexOf('\\') + 1).ToUpperInvariant(); }

        public static string Link(string mainText, string mainName, IBasSourceResolver resolver, List<ProgramModuleInfo> modules)
        {
            mainText ??= string.Empty;
            int mainLines = mainText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Length;
            modules.Add(new ProgramModuleInfo { Name = mainName, Kind = "main", StartLine = 1, EndLine = mainLines });
            if (resolver == null) return mainText;

            var sb = new StringBuilder(mainText.Replace("\r\n", "\n").Replace('\r', '\n'));
            int lineCount = mainLines;
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var moduleQueue = new List<(string Name, string Text)>();
            string mainBare = Bare(mainName);

            // Sibling modules: any other .BAS file that includes one of the same (non-built-in) include files as main, or that is listed in <MAIN>.MAK.
            var mainIncludes = FindIncludes(mainText).Where(f => !IsBuiltInInclude(f)).Select(Bare).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var makeList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (resolver.TryReadText(System.IO.Path.GetFileNameWithoutExtension(mainBare) + ".MAK", out var mak))
                foreach (var l in mak.Replace("\r", "").Split('\n')) { var n = l.Trim().Trim('"'); if (n.Length > 0) makeList.Add(System.IO.Path.GetFileNameWithoutExtension(Bare(n))); }

            if (mainIncludes.Count > 0 || makeList.Count > 0)
            {
                foreach (var (name, text) in resolver.EnumerateModules())
                {
                    if (Bare(name).Equals(mainBare, StringComparison.OrdinalIgnoreCase)) continue;
                    bool listed = makeList.Contains(System.IO.Path.GetFileNameWithoutExtension(Bare(name)));
                    bool shares = FindIncludes(text).Where(f => !IsBuiltInInclude(f)).Select(Bare).Any(mainIncludes.Contains);
                    if (listed || shares) moduleQueue.Add((name, text));
                }
            }

            void Append(string name, string text, string kind)
            {
                string body = text.Replace("\r\n", "\n").Replace('\r', '\n');
                sb.Append("\n' ===== ").Append(kind.ToUpperInvariant()).Append(' ').Append(name.ToUpperInvariant()).Append(" =====");
                lineCount += 1; // the "\n" before the banner starts line lineCount+1 (banner itself)
                int start = lineCount + 1;
                sb.Append('\n').Append(body);
                int bodyLines = body.Split('\n').Length;
                lineCount += bodyLines;
                modules.Add(new ProgramModuleInfo { Name = name.ToUpperInvariant(), Kind = kind, StartLine = start, EndLine = lineCount });
            }

            var texts = new List<(string Name, string Text, string Kind)>();
            texts.Add((mainName, mainText, "main"));
            texts.AddRange(moduleQueue.Select(m => (m.Name, m.Text, "module")));

            var pendingIncludes = new List<(string Name, string Text)>();
            foreach (var t in texts)
            {
                foreach (var inc in FindIncludes(t.Text))
                {
                    if (IsBuiltInInclude(inc)) continue;
                    if (!included.Add(Bare(inc))) continue;
                    if (resolver.TryReadText(inc, out var incText)) pendingIncludes.Add((Bare(inc), incText));
                }
            }
            foreach (var inc in pendingIncludes) Append(inc.Name, inc.Text, "include");
            foreach (var m in moduleQueue) Append(m.Name, m.Text, "module");
            return sb.ToString();
        }
    }
}
