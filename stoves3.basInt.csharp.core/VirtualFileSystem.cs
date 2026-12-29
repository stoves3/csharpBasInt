using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace stoves3.basInt.csharp.core
{
    public enum VirtualDriveType
    {
        Floppy35,
        Floppy525,
        HardDisk,
        RamDisk,
        CdRom
    }

    public class VirtualDrive
    {
        public char Letter { get; init; }
        public string Label { get; set; }
        public VirtualDriveType DriveType { get; set; }
        public long CapacityBytes { get; set; }
        public bool ReadOnly { get; set; }
        public string MountDescription { get; set; }
    }

    public class VirtualFileEntry
    {
        public char DriveLetter { get; set; }
        public string Directory { get; set; } = "\\";
        public string FileName { get; set; }
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public string Category { get; set; } = "Data"; // Program, Data, Image, Library, Output
        public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

        public string FullDosPath
        {
            get
            {
                string dir = string.IsNullOrWhiteSpace(Directory) ? "\\" : Directory;
                if (!dir.StartsWith("\\")) dir = "\\" + dir;
                if (!dir.EndsWith("\\")) dir += "\\";
                return $"{char.ToUpperInvariant(DriveLetter)}:{dir}{FileName}".ToUpperInvariant();
            }
        }
    }

    public class OpenFileHandleInfo
    {
        public int HandleNumber { get; init; }
        public string DosPath { get; init; }
        public string Mode { get; init; }
        public long PositionBytes { get; set; }
    }

    /// <summary>
    /// Simulated MS-DOS filesystem with configurable drive letters (A:, C:, D:, ...),
    /// directory paths, uploaded program/data/image/library assets, and live QBasic file I/O.
    /// </summary>
    public class VirtualFileSystem
    {
        private readonly object _lock = new object();
        private readonly Dictionary<char, VirtualDrive> _drives = new Dictionary<char, VirtualDrive>();
        private readonly Dictionary<string, VirtualFileEntry> _files = new Dictionary<string, VirtualFileEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, OpenFileHandleInfo> _openHandles = new Dictionary<int, OpenFileHandleInfo>();
        private long _version;

        public char CurrentDrive { get; private set; } = 'C';
        public string CurrentDirectory { get; private set; } = "\\QBASIC";
        public long Version => System.Threading.Interlocked.Read(ref _version);

        public event Action Changed;

        private void NotifyChanged()
        {
            System.Threading.Interlocked.Increment(ref _version);
            Changed?.Invoke();
        }

        public VirtualFileSystem()
        {
            MountDrive('A', "GAME_DISK", VirtualDriveType.Floppy35, 1474560, false, "3.5\" Floppy Drive (1.44 MB)");
            MountDrive('C', "MSDOS_HDD", VirtualDriveType.HardDisk, 41943040, false, "Primary IDE Hard Drive (40 MB)");
            MountDrive('D', "ASSETS_CD", VirtualDriveType.RamDisk, 16777216, false, "Virtual Asset & Data Volume (16 MB)");
            RegisterDirChainLocked('C', "\\QBASIC");
        }

        public void MountDrive(char letter, string label, VirtualDriveType type, long capacityBytes, bool readOnly = false, string description = null)
        {
            char upper = char.ToUpperInvariant(letter);
            if (upper < 'A' || upper > 'Z') throw new ArgumentOutOfRangeException(nameof(letter));

            lock (_lock)
            {
                _drives[upper] = new VirtualDrive
                {
                    Letter = upper,
                    Label = string.IsNullOrWhiteSpace(label) ? $"DRIVE_{upper}" : label.ToUpperInvariant(),
                    DriveType = type,
                    CapacityBytes = capacityBytes,
                    ReadOnly = readOnly,
                    MountDescription = description ?? $"{type} ({capacityBytes / 1024:N0} KB)"
                };
                RegisterDirChainLocked(upper, "\\");
            }
            NotifyChanged();
        }

        public bool RemoveDrive(char letter)
        {
            char upper = char.ToUpperInvariant(letter);
            if (upper == 'C') return false; // Keep system drive C:
            lock (_lock)
            {
                if (!_drives.Remove(upper)) return false;
                var toRemove = _files.Values.Where(f => f.DriveLetter == upper).Select(f => f.FullDosPath).ToList();
                foreach (var k in toRemove) _files.Remove(k);
                string prefix = $"{upper}:";
                _directories.RemoveWhere(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                if (CurrentDrive == upper)
                {
                    CurrentDrive = 'C';
                    CurrentDirectory = "\\QBASIC";
                }
            }
            NotifyChanged();
            return true;
        }

        public void SetWorkingLocation(char drive, string directory)
        {
            char upper = char.ToUpperInvariant(drive);
            lock (_lock)
            {
                if (!_drives.ContainsKey(upper)) return;
                CurrentDrive = upper;
                CurrentDirectory = NormalizeDir(directory);
                RegisterDirChainLocked(upper, CurrentDirectory);
            }
            NotifyChanged();
        }

        public string CreateDirectory(string dosPath)
        {
            var (drive, dir) = ResolveDirectoryPath(dosPath);
            lock (_lock)
            {
                if (!_drives.ContainsKey(drive))
                {
                    MountDrive(drive, $"DISK_{drive}", VirtualDriveType.RamDisk, 16777216);
                }
                RegisterDirChainLocked(drive, dir);
            }
            NotifyChanged();
            return FormatDirKey(drive, dir);
        }

        public bool DirectoryExists(string dosPath)
        {
            var (drive, dir) = ResolveDirectoryPath(dosPath);
            string normDir = NormalizeDir(dir);
            if (normDir == "\\")
            {
                lock (_lock) return _drives.ContainsKey(drive);
            }
            string key = FormatDirKey(drive, normDir);
            string prefix = normDir + "\\";
            lock (_lock)
            {
                if (_directories.Contains(key)) return true;
                return _files.Values.Any(f =>
                {
                    if (f.DriveLetter != drive) return false;
                    string fd = NormalizeDir(f.Directory);
                    return fd.Equals(normDir, StringComparison.OrdinalIgnoreCase) ||
                           fd.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                });
            }
        }

        public (char Drive, string Directory) ResolveDirectoryPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return (CurrentDrive, CurrentDirectory);

            string p = rawPath.Trim().Replace('/', '\\');
            char drive = CurrentDrive;
            if (p.Length >= 2 && p[1] == ':')
            {
                drive = char.ToUpperInvariant(p[0]);
                p = p.Substring(2);
                if (string.IsNullOrEmpty(p))
                    return (drive, drive == CurrentDrive ? CurrentDirectory : "\\");
            }

            if (p.StartsWith("\\"))
                return (drive, NormalizeDir(p));

            string baseDir = drive == CurrentDrive ? CurrentDirectory : "\\";
            return (drive, NormalizeDir(baseDir.TrimEnd('\\') + "\\" + p));
        }

        public List<string> GetAllDirectories()
        {
            lock (_lock)
            {
                return _directories.OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        public List<string> GetSubdirectories(char drive, string directory)
        {
            char upper = char.ToUpperInvariant(drive);
            string normDir = NormalizeDir(directory);
            string dirPrefix = normDir == "\\" ? $"{upper}:\\" : $"{upper}:{normDir}\\";
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            lock (_lock)
            {
                foreach (var d in _directories)
                {
                    if (!d.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase) || d.Length <= dirPrefix.Length) continue;
                    string rem = d.Substring(dirPrefix.Length);
                    int slash = rem.IndexOf('\\');
                    string child = slash >= 0 ? rem.Substring(0, slash) : rem;
                    if (!string.IsNullOrEmpty(child)) result.Add(child.ToUpperInvariant());
                }

                string fileDirPrefix = normDir == "\\" ? "\\" : normDir + "\\";
                foreach (var f in _files.Values)
                {
                    if (f.DriveLetter != upper) continue;
                    string fd = NormalizeDir(f.Directory);
                    if (fd.StartsWith(fileDirPrefix, StringComparison.OrdinalIgnoreCase) && fd.Length > fileDirPrefix.Length)
                    {
                        string rem = fd.Substring(fileDirPrefix.Length);
                        int slash = rem.IndexOf('\\');
                        string child = slash >= 0 ? rem.Substring(0, slash) : rem;
                        if (!string.IsNullOrEmpty(child)) result.Add(child.ToUpperInvariant());
                    }
                }
            }
            return result.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void RegisterDirChainLocked(char drive, string directory)
        {
            char upper = char.ToUpperInvariant(drive);
            string norm = NormalizeDir(directory);
            _directories.Add(FormatDirKey(upper, "\\"));
            if (norm == "\\") return;

            var parts = norm.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            string cur = "";
            foreach (var part in parts)
            {
                cur += "\\" + part;
                _directories.Add(FormatDirKey(upper, cur));
            }
        }

        private static string FormatDirKey(char drive, string normDir)
        {
            string d = NormalizeDir(normDir);
            return $"{char.ToUpperInvariant(drive)}:{d}".ToUpperInvariant();
        }

        public VirtualFileEntry WriteFile(string dosPath, byte[] bytes, string category = null)
        {
            var (drive, dir, name) = ParseDosPath(dosPath);
            lock (_lock)
            {
                if (!_drives.ContainsKey(drive))
                {
                    MountDrive(drive, $"DISK_{drive}", VirtualDriveType.RamDisk, 16777216);
                }

                RegisterDirChainLocked(drive, dir);

                var entry = new VirtualFileEntry
                {
                    DriveLetter = drive,
                    Directory = dir,
                    FileName = name.ToUpperInvariant(),
                    Content = bytes ?? Array.Empty<byte>(),
                    Category = category ?? InferCategory(name),
                    ModifiedUtc = DateTime.UtcNow
                };
                _files[entry.FullDosPath] = entry;
                NotifyChanged();
                return entry;
            }
        }

        public VirtualFileEntry WriteTextFile(string dosPath, string text, string category = null)
        {
            return WriteFile(dosPath, Encoding.UTF8.GetBytes(text ?? string.Empty), category);
        }

        public bool TryGetFile(string dosPath, out VirtualFileEntry entry)
        {
            string trimmed = (dosPath ?? string.Empty).Trim().Replace('/', '\\');
            bool hasExplicitDrive = trimmed.Length >= 2 && trimmed[1] == ':';
            bool hasRootSlash = hasExplicitDrive
                ? trimmed.Length >= 3 && trimmed[2] == '\\'
                : trimmed.StartsWith("\\");

            var (drive, dir, name) = ParseDosPath(dosPath);
            string full = BuildFullPath(drive, dir, name);
            lock (_lock)
            {
                if (_files.TryGetValue(full, out entry)) return true;

                // Only fall back to loose filename search when the path did NOT specify an explicit drive or root folder.
                // Drive-probing programs (e.g. SKETCH2.BAS: OPEN "A:POINTER", "B:POINTER", "C:\POINTER") rely on ERR 53
                // when the file is absent from the requested drive/root.
                if (hasExplicitDrive || hasRootSlash)
                {
                    entry = null;
                    return false;
                }

                entry = _files.Values.FirstOrDefault(f =>
                    f.DriveLetter == CurrentDrive && f.FileName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? _files.Values.FirstOrDefault(f => f.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));
                return entry != null;
            }
        }

        /// <summary>
        /// Searches mounted files by bare filename (current drive first, then any drive).
        /// Intended for forgiving BLOAD asset fallback when no ON ERROR handler is installed,
        /// without relaxing strict explicit-drive checks in <see cref="TryGetFile"/>.
        /// </summary>
        public bool TryFindFileByName(string dosPathOrName, out VirtualFileEntry entry)
        {
            entry = null;
            string cleaned = (dosPathOrName ?? string.Empty).Trim().Replace('/', '\\');
            int slash = cleaned.LastIndexOf('\\');
            string bareName = slash >= 0 ? cleaned.Substring(slash + 1) : cleaned;
            int colon = bareName.LastIndexOf(':');
            if (colon >= 0) bareName = bareName.Substring(colon + 1);
            if (string.IsNullOrWhiteSpace(bareName)) return false;

            lock (_lock)
            {
                entry = _files.Values.FirstOrDefault(f =>
                    f.DriveLetter == CurrentDrive && f.FileName.Equals(bareName, StringComparison.OrdinalIgnoreCase))
                    ?? _files.Values.FirstOrDefault(f => f.FileName.Equals(bareName, StringComparison.OrdinalIgnoreCase));
                return entry != null;
            }
        }

        public bool DeleteFile(string dosPath)
        {
            var (drive, dir, name) = ParseDosPath(dosPath);
            string full = BuildFullPath(drive, dir, name);
            lock (_lock)
            {
                bool removed = _files.Remove(full);
                if (removed) NotifyChanged();
                return removed;
            }
        }

        public int DeleteMatchingFiles(string maskPath)
        {
            if (string.IsNullOrWhiteSpace(maskPath)) return 0;
            var (drive, dir, pattern) = ParseDosPath(maskPath);
            if (pattern == "*.*") pattern = "*";
            string normDir = NormalizeDir(dir);
            var rx = BuildWildcardRegex(pattern);

            int count = 0;
            lock (_lock)
            {
                var keys = _files.Values
                    .Where(f => f.DriveLetter == drive && NormalizeDir(f.Directory).Equals(normDir, StringComparison.OrdinalIgnoreCase) && rx.IsMatch(f.FileName))
                    .Select(f => f.FullDosPath)
                    .ToList();
                foreach (var k in keys)
                {
                    if (_files.Remove(k)) count++;
                }
            }
            if (count > 0) NotifyChanged();
            return count;
        }

        public static System.Text.RegularExpressions.Regex BuildWildcardRegex(string pattern)
        {
            string p = string.IsNullOrWhiteSpace(pattern) || pattern == "*.*" ? "*" : pattern;
            string rxPattern = "^" + System.Text.RegularExpressions.Regex.Escape(p)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return new System.Text.RegularExpressions.Regex(rxPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public bool MoveFile(string existingFullPath, char targetDrive, string targetDirectory)
        {
            lock (_lock)
            {
                if (!_files.TryGetValue(existingFullPath, out var existing)) return false;
                char upper = char.ToUpperInvariant(targetDrive);
                if (!_drives.ContainsKey(upper)) return false;

                _files.Remove(existingFullPath);
                existing.DriveLetter = upper;
                existing.Directory = NormalizeDir(targetDirectory);
                existing.ModifiedUtc = DateTime.UtcNow;
                RegisterDirChainLocked(upper, existing.Directory);
                _files[existing.FullDosPath] = existing;
            }
            NotifyChanged();
            return true;
        }

        public void RegisterOpenHandle(int handleNum, string dosPath, string mode)
        {
            lock (_lock)
            {
                _openHandles[handleNum] = new OpenFileHandleInfo
                {
                    HandleNumber = handleNum,
                    DosPath = dosPath.ToUpperInvariant(),
                    Mode = mode.ToUpperInvariant(),
                    PositionBytes = 0
                };
            }
            NotifyChanged();
        }

        public void UpdateHandlePosition(int handleNum, long pos)
        {
            lock (_lock)
            {
                if (_openHandles.TryGetValue(handleNum, out var info))
                {
                    info.PositionBytes = pos;
                }
            }
        }

        public void UnregisterOpenHandle(int handleNum)
        {
            lock (_lock)
            {
                _openHandles.Remove(handleNum);
            }
            NotifyChanged();
        }

        public void ClearAllOpenHandles()
        {
            lock (_lock)
            {
                _openHandles.Clear();
            }
            NotifyChanged();
        }

        public List<VirtualDrive> GetDrives()
        {
            lock (_lock)
            {
                return _drives.Values.OrderBy(d => d.Letter).ToList();
            }
        }

        public List<VirtualFileEntry> GetAllFiles()
        {
            lock (_lock)
            {
                return _files.Values.OrderBy(f => f.DriveLetter).ThenBy(f => f.Directory).ThenBy(f => f.FileName).ToList();
            }
        }

        public List<VirtualFileEntry> GetFilesOnDrive(char driveLetter)
        {
            char upper = char.ToUpperInvariant(driveLetter);
            lock (_lock)
            {
                return _files.Values
                    .Where(f => f.DriveLetter == upper)
                    .OrderBy(f => f.Directory)
                    .ThenBy(f => f.FileName)
                    .ToList();
            }
        }

        public long GetDriveUsedBytes(char driveLetter)
        {
            char upper = char.ToUpperInvariant(driveLetter);
            lock (_lock)
            {
                return _files.Values.Where(f => f.DriveLetter == upper).Sum(f => (long)f.Content.Length);
            }
        }

        public List<OpenFileHandleInfo> GetOpenHandles()
        {
            lock (_lock)
            {
                return _openHandles.Values.OrderBy(h => h.HandleNumber).ToList();
            }
        }

        public record DosFindEntry(string Name, int SizeBytes, byte Attributes);

        /// <summary>
        /// Enumerates subdirectories and files matching an MS-DOS wildcard mask (e.g. "C:\QBASIC\*.*", "DATA\*.DN1")
        /// for INT 21h AH=4Eh/4Fh (FindFirst / FindNext).
        /// </summary>
        public List<DosFindEntry> EnumerateDosEntries(string maskPath, int attrMask)
        {
            var (drive, dir, pattern) = ParseDosPath(string.IsNullOrWhiteSpace(maskPath) ? "*.*" : maskPath);
            if (pattern == "*.*") pattern = "*";
            string normDir = NormalizeDir(dir);
            string dirPrefix = normDir == "\\" ? "\\" : normDir + "\\";

            string rxPattern = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            var rx = new System.Text.RegularExpressions.Regex(rxPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            var results = new List<DosFindEntry>();
            bool includeDirs = (attrMask & 0x10) != 0;

            lock (_lock)
            {
                // Collect unique immediate child directories under normDir on this drive (both explicit and implied by files)
                if (includeDirs)
                {
                    var childDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    string keyPrefix = normDir == "\\" ? $"{drive}:\\" : $"{drive}:{normDir}\\";
                    foreach (var d in _directories)
                    {
                        if (!d.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase) || d.Length <= keyPrefix.Length) continue;
                        string remainder = d.Substring(keyPrefix.Length);
                        int slashIdx = remainder.IndexOf('\\');
                        string immediate = slashIdx >= 0 ? remainder.Substring(0, slashIdx) : remainder;
                        if (!string.IsNullOrEmpty(immediate) && rx.IsMatch(immediate))
                            childDirs.Add(immediate.ToUpperInvariant());
                    }
                    foreach (var f in _files.Values)
                    {
                        if (f.DriveLetter != drive) continue;
                        string fDir = NormalizeDir(f.Directory);
                        if (fDir.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase) && fDir.Length > dirPrefix.Length)
                        {
                            string remainder = fDir.Substring(dirPrefix.Length);
                            int slashIdx = remainder.IndexOf('\\');
                            string immediate = slashIdx >= 0 ? remainder.Substring(0, slashIdx) : remainder;
                            if (!string.IsNullOrEmpty(immediate) && rx.IsMatch(immediate))
                                childDirs.Add(immediate.ToUpperInvariant());
                        }
                    }
                    foreach (var d in childDirs.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        results.Add(new DosFindEntry(d, 0, 0x10));
                    }
                }

                // Collect files directly inside normDir on this drive
                foreach (var f in _files.Values.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase))
                {
                    if (f.DriveLetter != drive) continue;
                    string fDir = NormalizeDir(f.Directory);
                    if (!fDir.Equals(normDir, StringComparison.OrdinalIgnoreCase)) continue;
                    if (rx.IsMatch(f.FileName))
                    {
                        results.Add(new DosFindEntry(f.FileName.ToUpperInvariant(), f.Content?.Length ?? 0, 0x20));
                    }
                }

                // Fallback: if searching for a specific literal filename (no wildcards) not found in exact dir,
                // check TryGetFile fallback across current drive / mounted assets (consistent with QBasic OPEN)
                if (results.Count == 0 && !pattern.Contains('*') && !pattern.Contains('?'))
                {
                    var fallback = _files.Values.FirstOrDefault(f =>
                        f.DriveLetter == drive && f.FileName.Equals(pattern, StringComparison.OrdinalIgnoreCase))
                        ?? _files.Values.FirstOrDefault(f => f.FileName.Equals(pattern, StringComparison.OrdinalIgnoreCase));
                    if (fallback != null)
                    {
                        results.Add(new DosFindEntry(fallback.FileName.ToUpperInvariant(), fallback.Content?.Length ?? 0, 0x20));
                    }
                }
            }

            return results;
        }

        public (char Drive, string Directory, string FileName) ParseDosPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return (CurrentDrive, CurrentDirectory, "UNTITLED.DAT");

            string p = path.Trim().Replace('/', '\\');
            char drive = CurrentDrive;

            if (p.Length >= 2 && p[1] == ':')
            {
                drive = char.ToUpperInvariant(p[0]);
                p = p.Substring(2);
            }

            string baseDir = drive == CurrentDrive ? CurrentDirectory : "\\";
            string dir;
            string name;
            int lastSlash = p.LastIndexOf('\\');
            if (lastSlash >= 0)
            {
                string dirPart = p.Substring(0, lastSlash);
                name = p.Substring(lastSlash + 1);
                dir = p.StartsWith("\\") ? NormalizeDir(dirPart) : NormalizeDir(baseDir.TrimEnd('\\') + "\\" + dirPart);
            }
            else
            {
                dir = baseDir;
                name = p;
            }

            if (string.IsNullOrWhiteSpace(name)) name = "UNTITLED.DAT";
            return (drive, dir, name.ToUpperInvariant());
        }

        public static string NormalizeDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || dir == "\\" || dir == "/") return "\\";
            string d = dir.Trim().Replace('/', '\\').ToUpperInvariant();
            var segments = d.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            var stack = new List<string>(segments.Length);
            foreach (var seg in segments)
            {
                if (seg == ".") continue;
                if (seg == "..")
                {
                    if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                    continue;
                }
                stack.Add(seg);
            }
            return stack.Count == 0 ? "\\" : "\\" + string.Join("\\", stack);
        }

        private static string BuildFullPath(char drive, string dir, string name)
        {
            string d = NormalizeDir(dir);
            if (!d.EndsWith("\\")) d += "\\";
            return $"{char.ToUpperInvariant(drive)}:{d}{name}".ToUpperInvariant();
        }

        public static string InferCategory(string fileName)
        {
            string ext = System.IO.Path.GetExtension(fileName ?? "").ToUpperInvariant();
            return ext switch
            {
                ".BAS" => "Program",
                ".BI" or ".QLB" or ".LIB" or ".OBJ" => "Library",
                ".BMP" or ".PCX" or ".GIF" or ".PNG" or ".JPG" or ".BSV" or ".SPR" => "Image",
                ".WAV" or ".MID" or ".SND" => "Audio",
                _ => "Data"
            };
        }
    }
}
