using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace stoves3.basInt.csharp.core
{
    /// <summary>
    /// Simulates MS-DOS 5.0 COMMAND.COM internal/external commands invoked via QBasic <c>SHELL</c>:
    /// CD/CHDIR, ECHO/ECHO OFF/ECHO ON, ERASE/DEL, MD/MKDIR, COPY, DIR (with glued or spaced switches
    /// such as /B, /W, /P, /S, /A, /A:D, /A-D, /O:N, /O-N, /O:E, /O:S, /O:D, /L), wildcard matching (*, ?),
    /// output redirection (&gt;, &gt;&gt;, &gt;NUL), drive switching, and simulated QBASIC/QB /RUN invocations.
    /// </summary>
    public sealed class VirtualDosShell
    {
        public bool EchoEnabled { get; set; } = true;

        public void Reset() => EchoEnabled = true;

        public void Execute(string rawCommand, VirtualFileSystem fs, VirtualScreenBuffer screen, Action<string> log = null)
        {
            if (string.IsNullOrWhiteSpace(rawCommand) || fs == null) return;
            string cmd = rawCommand.Trim();
            log?.Invoke($"Virtual DOS SHELL: {cmd}");

            // Strip leading '@' (batch/command echo suppression)
            if (cmd.StartsWith("@"))
            {
                cmd = cmd.Substring(1).TrimStart();
                if (string.IsNullOrEmpty(cmd)) return;
            }

            // Parse redirection (>, >>, >NUL, >>NUL) outside quotes
            ParseRedirection(cmd, out string cmdBody, out string redirectTarget, out bool appendRedirect);
            bool discardOutput = IsNulDevice(redirectTarget);

            void Emit(string text)
            {
                if (discardOutput) return;
                if (!string.IsNullOrEmpty(redirectTarget))
                {
                    WriteRedirectedOutput(fs, redirectTarget, text, appendRedirect);
                    appendRedirect = true;
                }
                else if (screen != null && text.Length > 0)
                {
                    var normalized = text.Replace("\r\n", "\n");
                    var lines = normalized.Split('\n');
                    int count = normalized.EndsWith('\n') ? lines.Length - 1 : lines.Length;
                    for (int i = 0; i < count; i++)
                    {
                        screen.WriteText(lines[i], appendNewLine: i < count - 1 || normalized.EndsWith('\n'));
                    }
                }
            }

            // Handle bare drive switch (e.g. "A:", "C:")
            if (cmdBody.Length == 2 && char.IsLetter(cmdBody[0]) && cmdBody[1] == ':')
            {
                char targetDrive = char.ToUpperInvariant(cmdBody[0]);
                if (fs.GetDrives().Any(d => d.Letter == targetDrive))
                {
                    fs.SetWorkingLocation(targetDrive, targetDrive == fs.CurrentDrive ? fs.CurrentDirectory : "\\");
                }
                else
                {
                    Emit("Invalid drive specification\r\n");
                }
                return;
            }

            // Extract command verb (stopping at whitespace, '/', '\\', or '.') so glued forms like
            // "dir/a/on/b", "cd..", "cd\", "echo.", "md\sub" parse accurately like MS-DOS 5 COMMAND.COM.
            string verb = ExtractVerb(cmdBody, out string rest);
            string upperVerb = verb.ToUpperInvariant();

            switch (upperVerb)
            {
                case "ECHO":
                    ExecuteEcho(rest, Emit);
                    break;

                case "CD":
                case "CHDIR":
                    ExecuteCd(rest, fs, Emit);
                    break;

                case "MD":
                case "MKDIR":
                    ExecuteMkDir(rest, fs, Emit);
                    break;

                case "DEL":
                case "ERASE":
                    ExecuteDelete(rest, fs, Emit);
                    break;

                case "COPY":
                    ExecuteCopy(rest, fs, Emit);
                    break;

                case "DIR":
                    ExecuteDir(rest, fs, Emit);
                    break;

                case "QBASIC":
                case "QB":
                    ExecuteSimulatedQBasic(upperVerb, rest, fs, Emit, log);
                    break;

                case "CLS":
                    if (!discardOutput && string.IsNullOrEmpty(redirectTarget))
                        screen?.Cls(0);
                    break;

                case "REM":
                    break;

                default:
                    // Handle full path like C:\DOS\QBASIC.EXE /RUN *.BAS
                    string baseName = Path.GetFileNameWithoutExtension(verb.Replace('\\', '/')).ToUpperInvariant();
                    if (baseName is "QBASIC" or "QB")
                    {
                        ExecuteSimulatedQBasic(baseName, rest, fs, Emit, log);
                    }
                    else
                    {
                        log?.Invoke($"Virtual DOS SHELL: unsupported command '{cmdBody}' (ignored).");
                    }
                    break;
            }
        }

        private void ExecuteEcho(string rest, Action<string> emit)
        {
            if (string.IsNullOrEmpty(rest))
            {
                emit(EchoEnabled ? "ECHO is on\r\n" : "ECHO is off\r\n");
                return;
            }
            if (rest == ".")
            {
                emit("\r\n");
                return;
            }
            string trimmed = rest.TrimStart();
            if (trimmed.Equals("OFF", StringComparison.OrdinalIgnoreCase))
            {
                EchoEnabled = false;
                return;
            }
            if (trimmed.Equals("ON", StringComparison.OrdinalIgnoreCase))
            {
                EchoEnabled = true;
                return;
            }
            // Strip the single separator space after ECHO (preserve leading spaces inside the message)
            string payload = rest.StartsWith(' ') || rest.StartsWith('\t') ? rest.Substring(1) : rest;
            emit(payload + "\r\n");
        }

        private static void ExecuteCd(string rest, VirtualFileSystem fs, Action<string> emit)
        {
            string arg = rest.Trim().Trim('"');
            if (string.IsNullOrEmpty(arg))
            {
                emit($"{fs.CurrentDrive}:{fs.CurrentDirectory}\r\n");
                return;
            }

            // Drive query form: "CD A:"
            if (arg.Length == 2 && char.IsLetter(arg[0]) && arg[1] == ':')
            {
                char d = char.ToUpperInvariant(arg[0]);
                emit($"{d}:{(d == fs.CurrentDrive ? fs.CurrentDirectory : "\\")}\r\n");
                return;
            }

            var (drive, dir) = fs.ResolveDirectoryPath(arg);
            if (!fs.DirectoryExists($"{drive}:{dir}"))
            {
                emit("Invalid directory\r\n");
                return;
            }
            fs.SetWorkingLocation(drive, dir);
        }

        private static void ExecuteMkDir(string rest, VirtualFileSystem fs, Action<string> emit)
        {
            string arg = rest.Trim().Trim('"');
            if (string.IsNullOrEmpty(arg))
            {
                emit("Required parameter missing\r\n");
                return;
            }
            fs.CreateDirectory(arg);
        }

        private static void ExecuteDelete(string rest, VirtualFileSystem fs, Action<string> emit)
        {
            var tokens = SplitArgsAndSwitches(rest);
            var targets = tokens.Where(t => !t.StartsWith("/")).ToList();
            if (targets.Count == 0)
            {
                emit("Required parameter missing\r\n");
                return;
            }

            foreach (var raw in targets)
            {
                string target = raw.Trim('"');
                if (target.Contains('*') || target.Contains('?'))
                {
                    int deleted = fs.DeleteMatchingFiles(target);
                    if (deleted == 0) emit("File not found\r\n");
                }
                else
                {
                    // If user passed a directory name, MS-DOS DEL deletes *.* in that directory
                    if (fs.DirectoryExists(target) && !fs.TryGetFile(target, out _))
                    {
                        var (d, dir) = fs.ResolveDirectoryPath(target);
                        fs.DeleteMatchingFiles($"{d}:{(dir == "\\" ? "\\" : dir + "\\")}*.*");
                    }
                    else if (!fs.DeleteFile(target))
                    {
                        // Also allow deleting by bare filename in fallback match if present on current drive
                        if (fs.TryGetFile(target, out var fallback))
                            fs.DeleteFile(fallback.FullDosPath);
                    }
                }
            }
        }

        private static void ExecuteCopy(string rest, VirtualFileSystem fs, Action<string> emit)
        {
            var tokens = SplitArgsAndSwitches(rest);
            var args = tokens.Where(t => !t.StartsWith("/")).Select(t => t.Trim('"')).ToList();
            if (args.Count < 1)
            {
                emit("Required parameter missing\r\n");
                return;
            }

            string srcArg = args[0];
            string dstArg = args.Count >= 2 ? args[1] : $"{fs.CurrentDrive}:{(fs.CurrentDirectory == "\\" ? "\\" : fs.CurrentDirectory + "\\")}";

            // Support simple concatenation: COPY a + b c
            if (args.Count >= 3 && args.Contains("+"))
            {
                var srcParts = string.Join(" ", args.Take(args.Count - 1))
                    .Split('+', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim().Trim('"'))
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToList();
                string concatDst = args[^1];
                using var ms = new MemoryStream();
                foreach (var part in srcParts)
                {
                    if (fs.TryGetFile(part, out var f)) ms.Write(f.Content, 0, f.Content.Length);
                }
                fs.WriteFile(concatDst, ms.ToArray());
                emit("        1 file(s) copied\r\n");
                return;
            }

            bool dstIsDir = dstArg.EndsWith('\\') || dstArg.EndsWith('/') ||
                            (dstArg.Length == 2 && char.IsLetter(dstArg[0]) && dstArg[1] == ':') ||
                            (args.Count >= 2 && fs.DirectoryExists(dstArg) && !fs.TryGetFile(dstArg, out _));

            int copied = 0;
            if (srcArg.Contains('*') || srcArg.Contains('?'))
            {
                var (srcDrive, srcDir, srcPattern) = fs.ParseDosPath(srcArg);
                var rx = VirtualFileSystem.BuildWildcardRegex(srcPattern);
                var matches = fs.GetFilesOnDrive(srcDrive)
                    .Where(f => VirtualFileSystem.NormalizeDir(f.Directory).Equals(VirtualFileSystem.NormalizeDir(srcDir), StringComparison.OrdinalIgnoreCase) && rx.IsMatch(f.FileName))
                    .ToList();

                var (dstDrive, dstDir) = dstIsDir ? fs.ResolveDirectoryPath(dstArg) : (fs.CurrentDrive, fs.CurrentDirectory);
                foreach (var m in matches)
                {
                    string targetPath = dstIsDir
                        ? $"{dstDrive}:{(dstDir == "\\" ? "\\" : dstDir + "\\")}{m.FileName}"
                        : dstArg;
                    fs.WriteFile(targetPath, m.Content.ToArray(), m.Category);
                    copied++;
                }
            }
            else if (fs.TryGetFile(srcArg, out var src))
            {
                string targetPath = dstArg;
                if (dstIsDir)
                {
                    var (dstDrive, dstDir) = fs.ResolveDirectoryPath(dstArg);
                    targetPath = $"{dstDrive}:{(dstDir == "\\" ? "\\" : dstDir + "\\")}{src.FileName}";
                }
                fs.WriteFile(targetPath, src.Content.ToArray(), src.Category);
                copied = 1;
            }

            if (copied == 0)
                emit("File not found\r\n");
            else
                emit($"        {copied} file(s) copied\r\n");
        }

        private static void ExecuteDir(string rest, VirtualFileSystem fs, Action<string> emit)
        {
            var tokens = SplitArgsAndSwitches(rest);
            bool bare = false;
            bool wide = false;
            bool recurse = false;
            bool lower = false;
            bool? wantDirsOnly = null; // true = /A:D, false = /A-D, null = both
            char sortKey = 'N'; // default or /O:N
            bool sortDesc = false;
            bool dirsFirst = false;

            var pathArgs = new List<string>();
            foreach (var tok in tokens)
            {
                if (!tok.StartsWith("/"))
                {
                    pathArgs.Add(tok.Trim('"'));
                    continue;
                }

                string sw = tok.Substring(1).ToUpperInvariant();
                if (sw == "B") bare = true;
                else if (sw == "W") wide = true;
                else if (sw == "P") { /* accepted; virtual output is non-blocking */ }
                else if (sw == "S") recurse = true;
                else if (sw == "L") lower = true;
                else if (sw == "A") wantDirsOnly = null;
                else if (sw.StartsWith("A"))
                {
                    string attr = sw.Substring(1).TrimStart(':');
                    if (attr == "D") wantDirsOnly = true;
                    else if (attr == "-D") wantDirsOnly = false;
                    else if (string.IsNullOrEmpty(attr)) wantDirsOnly = null;
                }
                else if (sw == "O") { sortKey = 'N'; sortDesc = false; }
                else if (sw.StartsWith("O"))
                {
                    string ord = sw.Substring(1).TrimStart(':');
                    foreach (char ch in ord)
                    {
                        if (ch == '-') { sortDesc = true; continue; }
                        if (ch == 'G') { dirsFirst = true; sortDesc = false; continue; }
                        if (ch is 'N' or 'E' or 'S' or 'D')
                        {
                            sortKey = ch;
                        }
                    }
                }
            }

            string rawMask = pathArgs.Count > 0 ? pathArgs[0] : "*.*";
            char drive;
            string dir;
            string pattern;

            if (rawMask.Length == 2 && char.IsLetter(rawMask[0]) && rawMask[1] == ':')
            {
                drive = char.ToUpperInvariant(rawMask[0]);
                dir = drive == fs.CurrentDrive ? fs.CurrentDirectory : "\\";
                pattern = "*";
            }
            else if (rawMask.EndsWith('\\') || rawMask.EndsWith('/'))
            {
                (drive, dir) = fs.ResolveDirectoryPath(rawMask);
                pattern = "*";
            }
            else if (!rawMask.Contains('*') && !rawMask.Contains('?') && fs.DirectoryExists(rawMask) && !fs.TryGetFile(rawMask, out _))
            {
                (drive, dir) = fs.ResolveDirectoryPath(rawMask);
                pattern = "*";
            }
            else
            {
                (drive, dir, pattern) = fs.ParseDosPath(rawMask);
            }

            if (pattern == "*.*") pattern = "*";
            var rx = VirtualFileSystem.BuildWildcardRegex(pattern);

            var entries = CollectDirEntries(fs, drive, dir, rx, wantDirsOnly, recurse);
            entries = SortDirEntries(entries, sortKey, sortDesc, dirsFirst);

            var sb = new StringBuilder();
            string FormatName(string name) => lower ? name.ToLowerInvariant() : name.ToUpperInvariant();

            if (bare)
            {
                foreach (var e in entries)
                {
                    string display = recurse ? e.FullDisplay : e.Name;
                    sb.Append(FormatName(display)).Append("\r\n");
                }
                emit(sb.ToString());
                return;
            }

            var drvObj = fs.GetDrives().FirstOrDefault(d => d.Letter == drive);
            string volLabel = drvObj?.Label ?? "VOLUME";
            sb.Append($" Volume in drive {drive} is {volLabel}\r\n");
            sb.Append($" Directory of {drive}:{VirtualFileSystem.NormalizeDir(dir)}\r\n\r\n");

            if (entries.Count == 0)
            {
                sb.Append("File not found\r\n");
                emit(sb.ToString());
                return;
            }

            if (wide)
            {
                int col = 0;
                foreach (var e in entries)
                {
                    string label = e.IsDir ? $"[{FormatName(e.Name)}]" : FormatName(e.Name);
                    sb.Append(label.PadRight(16));
                    col++;
                    if (col == 5)
                    {
                        sb.Append("\r\n");
                        col = 0;
                    }
                }
                if (col != 0) sb.Append("\r\n");
            }
            else
            {
                foreach (var e in entries)
                {
                    string name = FormatName(e.Name);
                    string date = e.ModifiedUtc.ToLocalTime().ToString("MM-dd-yy  hh:mmt");
                    if (e.IsDir)
                        sb.Append($"{name,-14} <DIR>          {date}\r\n");
                    else
                        sb.Append($"{name,-14} {e.SizeBytes,14:N0} {date}\r\n");
                }
            }

            int fileCount = entries.Count(e => !e.IsDir);
            long totalBytes = entries.Where(e => !e.IsDir).Sum(e => (long)e.SizeBytes);
            sb.Append($"        {fileCount} file(s)     {totalBytes:N0} bytes\r\n");
            emit(sb.ToString());
        }

        private sealed record ShellDirEntry(string Name, string FullDisplay, int SizeBytes, bool IsDir, DateTime ModifiedUtc);

        private static List<ShellDirEntry> CollectDirEntries(
            VirtualFileSystem fs, char drive, string dir, Regex rx, bool? wantDirsOnly, bool recurse)
        {
            var result = new List<ShellDirEntry>();
            string normDir = VirtualFileSystem.NormalizeDir(dir);
            string dirPrefix = normDir == "\\" ? "\\" : normDir + "\\";

            var subDirs = fs.GetSubdirectories(drive, normDir);
            if (wantDirsOnly != false)
            {
                foreach (var sd in subDirs)
                {
                    if (rx.IsMatch(sd))
                    {
                        result.Add(new ShellDirEntry(sd, $"{drive}:{dirPrefix}{sd}", 0, true, DateTime.UtcNow));
                    }
                }
            }

            if (wantDirsOnly != true)
            {
                foreach (var f in fs.GetFilesOnDrive(drive))
                {
                    if (!VirtualFileSystem.NormalizeDir(f.Directory).Equals(normDir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (rx.IsMatch(f.FileName))
                    {
                        result.Add(new ShellDirEntry(f.FileName.ToUpperInvariant(), f.FullDosPath, f.Content?.Length ?? 0, false, f.ModifiedUtc));
                    }
                }
            }

            if (recurse)
            {
                foreach (var sd in subDirs)
                {
                    result.AddRange(CollectDirEntries(fs, drive, dirPrefix + sd, rx, wantDirsOnly, true));
                }
            }

            return result;
        }

        private static List<ShellDirEntry> SortDirEntries(List<ShellDirEntry> entries, char key, bool desc, bool dirsFirst)
        {
            IOrderedEnumerable<ShellDirEntry> ordered = dirsFirst
                ? entries.OrderByDescending(e => e.IsDir)
                : entries.OrderBy(_ => 0);

            ordered = key switch
            {
                'E' => desc
                    ? ordered.ThenByDescending(e => Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase).ThenByDescending(e => e.Name, StringComparer.OrdinalIgnoreCase)
                    : ordered.ThenBy(e => Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
                'S' => desc
                    ? ordered.ThenByDescending(e => e.SizeBytes).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                    : ordered.ThenBy(e => e.SizeBytes).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
                'D' => desc
                    ? ordered.ThenByDescending(e => e.ModifiedUtc).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                    : ordered.ThenBy(e => e.ModifiedUtc).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
                _ => desc
                    ? ordered.ThenByDescending(e => e.Name, StringComparer.OrdinalIgnoreCase)
                    : ordered.ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            };

            return ordered.ToList();
        }

        private static void ExecuteSimulatedQBasic(
            string hostName, string rest, VirtualFileSystem fs, Action<string> emit, Action<string> log)
        {
            var tokens = SplitArgsAndSwitches(rest);
            bool runFlag = tokens.Any(t => t.Equals("/RUN", StringComparison.OrdinalIgnoreCase));
            var fileArgs = tokens.Where(t => !t.StartsWith("/")).Select(t => t.Trim('"')).ToList();
            string target = fileArgs.Count > 0 ? fileArgs[0] : string.Empty;

            if (string.IsNullOrEmpty(target))
            {
                string msg = $"[Simulated {hostName}] Launched interactive IDE (no file specified).\r\n";
                log?.Invoke(msg.TrimEnd());
                emit(msg);
                return;
            }

            var (drive, dir, pattern) = fs.ParseDosPath(target);
            if (pattern == "*.*") pattern = "*";
            var rx = VirtualFileSystem.BuildWildcardRegex(pattern);

            List<string> matches;
            if (target.Contains('*') || target.Contains('?'))
            {
                matches = fs.GetFilesOnDrive(drive)
                    .Where(f => VirtualFileSystem.NormalizeDir(f.Directory).Equals(VirtualFileSystem.NormalizeDir(dir), StringComparison.OrdinalIgnoreCase) && rx.IsMatch(f.FileName))
                    .Select(f => f.FileName)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            else if (fs.TryGetFile(target, out var single) || fs.TryGetFile(target + ".BAS", out single))
            {
                matches = new List<string> { single.FileName };
            }
            else
            {
                matches = new List<string>();
            }

            string modeLabel = runFlag ? "/RUN " : string.Empty;
            string resultMsg = matches.Count > 0
                ? $"[Simulated {hostName}] {modeLabel}{target} -> matched {matches.Count} file(s): {string.Join(", ", matches)}\r\n"
                : $"[Simulated {hostName}] {modeLabel}{target} -> File not found\r\n";

            log?.Invoke(resultMsg.TrimEnd());
            emit(resultMsg);
        }

        private static void WriteRedirectedOutput(VirtualFileSystem fs, string target, string content, bool append)
        {
            byte[] newBytes = Encoding.UTF8.GetBytes(content ?? string.Empty);
            if (append && fs.TryGetFile(target, out var existing))
            {
                byte[] combined = new byte[existing.Content.Length + newBytes.Length];
                System.Buffer.BlockCopy(existing.Content, 0, combined, 0, existing.Content.Length);
                System.Buffer.BlockCopy(newBytes, 0, combined, existing.Content.Length, newBytes.Length);
                fs.WriteFile(existing.FullDosPath, combined, existing.Category);
            }
            else
            {
                fs.WriteFile(target, newBytes, "Data");
            }
        }

        private static bool IsNulDevice(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            string t = target.Trim().TrimEnd(':').ToUpperInvariant();
            return t == "NUL" || t == "\\DEV\\NUL";
        }

        private static void ParseRedirection(string cmd, out string body, out string target, out bool append)
        {
            body = cmd;
            target = null;
            append = false;
            bool inQuotes = false;

            for (int i = 0; i < cmd.Length; i++)
            {
                char c = cmd[i];
                if (c == '"') { inQuotes = !inQuotes; continue; }
                if (!inQuotes && c == '>')
                {
                    append = i + 1 < cmd.Length && cmd[i + 1] == '>';
                    int start = append ? i + 2 : i + 1;
                    body = cmd.Substring(0, i).TrimEnd();
                    target = cmd.Substring(start).Trim().Trim('"');
                    return;
                }
            }
        }

        private static string ExtractVerb(string cmd, out string rest)
        {
            int i = 0;
            while (i < cmd.Length && cmd[i] != ' ' && cmd[i] != '\t' && cmd[i] != '/')
            {
                // Allow "cd..", "cd\", "md\", "echo." to split cleanly after the verb
                if ((cmd[i] == '.' || cmd[i] == '\\') && i >= 2)
                {
                    string prefix = cmd.Substring(0, i).ToUpperInvariant();
                    if (prefix is "CD" or "CHDIR" or "MD" or "MKDIR" or "ECHO")
                        break;
                }
                i++;
            }
            rest = i < cmd.Length ? cmd.Substring(i) : string.Empty;
            return cmd.Substring(0, i);
        }

        /// <summary>
        /// Splits a DOS command argument string into separate path arguments and switches,
        /// handling glued flags like "/a/on/w/b", "/a-d/on/b", "/b/a:d", and quoted paths.
        /// </summary>
        internal static List<string> SplitArgsAndSwitches(string input)
        {
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(input)) return tokens;

            var cur = new StringBuilder();
            bool inQuotes = false;

            void Flush()
            {
                if (cur.Length > 0)
                {
                    tokens.Add(cur.ToString());
                    cur.Clear();
                }
            }

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    cur.Append(c);
                    continue;
                }

                if (!inQuotes && (c == ' ' || c == '\t'))
                {
                    Flush();
                    continue;
                }

                if (!inQuotes && c == '/')
                {
                    Flush();
                    cur.Append(c);
                    continue;
                }

                cur.Append(c);
            }
            Flush();
            return tokens;
        }
    }
}
