using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.csharp.conversion
{
    public class RawUploadedFile
    {
        public string FileName { get; init; }
        public byte[] Bytes { get; init; } = Array.Empty<byte>();
    }

    public class ImportProgressReport
    {
        public int Percent { get; init; }
        public string Stage { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public int ProcessedFiles { get; init; }
        public int TotalFiles { get; init; }
        public bool IsComplete { get; init; }
    }

    public class ConvertedProgramEntry
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N");
        public string FileName { get; init; }
        public string Title { get; init; }
        public string SourceOrigin { get; init; } // "Built-in", "Uploaded", "ZIP Package"
        public string DosPath { get; init; }
        public string SourceCode { get; init; }
        public QBasicProgram Program { get; init; }
        public TranspileResult Transpiled { get; init; }
        public List<string> MountedAssetPaths { get; init; } = new List<string>();
        public byte[] OriginalSourceBytes { get; init; }
        public string SourceZipFileName { get; init; }
        public byte[] SourceZipBytes { get; init; }
        public bool WasDecodedFromBinary { get; init; }
        public string BinaryFormatLabel { get; init; }
        public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
    }

    public class PackageImportResult
    {
        public List<ConvertedProgramEntry> ImportedPrograms { get; } = new List<ConvertedProgramEntry>();
        public ConvertedProgramEntry PrimaryProgram { get; set; }
        public List<string> MountedAssetPaths { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public int ExtractedZipFilesCount { get; set; }
    }

    /// <summary>
    /// Processes uploaded .BAS files, companion assets/dependencies, and .ZIP archives:
    /// extracts ZIP packages, mounts all assets into the VirtualFileSystem, parses QBasic ASTs,
    /// transpiles to .NET C#, and emits granular progress updates throughout the pipeline.
    /// </summary>
    public static class BasPackageImporter
    {
        private sealed class ExpandedItem
        {
            public string RelativePath { get; init; }
            public string FileName { get; init; }
            public byte[] Bytes { get; init; }
            public string Origin { get; init; }
            public string PackageBaseName { get; init; }
            public string SourceZipFileName { get; init; }
            public byte[] SourceZipBytes { get; init; }
        }

        public static async Task<PackageImportResult> ImportAsync(
            IReadOnlyList<RawUploadedFile> uploads,
            VirtualFileSystem vfs,
            IProgress<ImportProgressReport> progress = null,
            Func<Task> yieldHook = null,
            CancellationToken cancellationToken = default)
        {
            var result = new PackageImportResult();
            if (uploads == null || uploads.Count == 0) return result;

            async Task ReportAsync(int pct, string stage, string detail, int done, int total, bool complete = false)
            {
                progress?.Report(new ImportProgressReport
                {
                    Percent = Math.Clamp(pct, 0, 100),
                    Stage = stage,
                    Detail = detail,
                    ProcessedFiles = done,
                    TotalFiles = total,
                    IsComplete = complete
                });
                if (yieldHook != null) await yieldHook();
            }

            await ReportAsync(5, "Inspecting upload", $"Preparing {uploads.Count} uploaded file(s)...", 0, uploads.Count);

            // Stage 1: Expand .zip packages and loose files
            var expanded = new List<ExpandedItem>();
            var explicitZipDirs = new List<string>();
            for (int uIdx = 0; uIdx < uploads.Count; uIdx++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var upload = uploads[uIdx];
                string ext = Path.GetExtension(upload.FileName ?? string.Empty);

                if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    string zipBase = Path.GetFileNameWithoutExtension(upload.FileName);
                    await ReportAsync(12, "Extracting ZIP package", $"Opening archive {upload.FileName} ({upload.Bytes.Length:N0} bytes)...", uIdx, uploads.Count);

                    try
                    {
                        using var ms = new MemoryStream(upload.Bytes, writable: false);
                        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

                        // Preserve explicit directory entries (including empty folders and archives with no root files)
                        foreach (var dirEntry in archive.Entries)
                        {
                            if (!IsZipDirectoryEntry(dirEntry.FullName) || ShouldIgnoreZipDirectory(dirEntry.FullName)) continue;
                            string relDir = SanitizeZipRelativePath(dirEntry.FullName);
                            if (!string.IsNullOrEmpty(relDir)) explicitZipDirs.Add(relDir);
                        }

                        var fileEntries = archive.Entries
                            .Where(e => !string.IsNullOrEmpty(e.Name) && !ShouldIgnoreZipEntry(e.FullName))
                            .ToList();

                        for (int eIdx = 0; eIdx < fileEntries.Count; eIdx++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var entry = fileEntries[eIdx];
                            string rel = SanitizeZipRelativePath(entry.FullName);
                            if (string.IsNullOrEmpty(rel)) continue;

                            using var es = entry.Open();
                            using var outMs = new MemoryStream();
                            await es.CopyToAsync(outMs, cancellationToken);

                            expanded.Add(new ExpandedItem
                            {
                                RelativePath = rel,
                                FileName = Path.GetFileName(rel),
                                Bytes = outMs.ToArray(),
                                Origin = $"ZIP ({upload.FileName})",
                                PackageBaseName = zipBase,
                                SourceZipFileName = Path.GetFileName(upload.FileName),
                                SourceZipBytes = upload.Bytes
                            });
                            result.ExtractedZipFilesCount++;

                            int pct = 15 + (int)(25.0 * (eIdx + 1) / Math.Max(1, fileEntries.Count));
                            await ReportAsync(pct, "Extracting ZIP package", $"Unzipped {rel} ({eIdx + 1}/{fileEntries.Count})", eIdx + 1, fileEntries.Count);
                        }
                    }
                    catch (InvalidDataException ex)
                    {
                        result.Warnings.Add($"Could not extract '{upload.FileName}': invalid or corrupt ZIP archive ({ex.Message}).");
                    }
                }
                else
                {
                    expanded.Add(new ExpandedItem
                    {
                        RelativePath = Path.GetFileName(upload.FileName ?? "UNTITLED.DAT"),
                        FileName = Path.GetFileName(upload.FileName ?? "UNTITLED.DAT"),
                        Bytes = upload.Bytes ?? Array.Empty<byte>(),
                        Origin = "Uploaded",
                        PackageBaseName = Path.GetFileNameWithoutExtension(upload.FileName ?? "UNTITLED")
                    });
                }
            }

            if (expanded.Count == 0 && explicitZipDirs.Count == 0)
            {
                await ReportAsync(100, "Complete", "No usable files were found in the upload.", 0, 0, complete: true);
                return result;
            }

            // Stage 2: Mount explicit directories and all files (preserving exact ZIP folder hierarchy)
            string baseDir = vfs.CurrentDirectory.TrimEnd('\\');
            char targetDrive = vfs.CurrentDrive;
            foreach (var relDir in explicitZipDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string relDosDir = relDir.Replace('/', '\\').TrimStart('\\');
                string dosDirPath = string.IsNullOrEmpty(baseDir)
                    ? $"{targetDrive}:\\{relDosDir}"
                    : $"{targetDrive}:{baseDir}\\{relDosDir}";
                vfs.CreateDirectory(dosDirPath);
            }

            var mountedPathsByItem = new Dictionary<ExpandedItem, string>();

            for (int i = 0; i < expanded.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = expanded[i];
                string relDos = item.RelativePath.Replace('/', '\\').TrimStart('\\');
                string dosPath = string.IsNullOrEmpty(baseDir)
                    ? $"{targetDrive}:\\{relDos}"
                    : $"{targetDrive}:{baseDir}\\{relDos}";

                var entry = vfs.WriteFile(dosPath, item.Bytes);
                mountedPathsByItem[item] = entry.FullDosPath;
                result.MountedAssetPaths.Add(entry.FullDosPath);

                int pct = 42 + (int)(20.0 * (i + 1) / Math.Max(1, expanded.Count));
                await ReportAsync(pct, "Mounting assets to Virtual DOS", $"Mounted {entry.FullDosPath} ({item.Bytes.Length:N0} B)", i + 1, expanded.Count);
            }

            // Stage 3: Decode, Parse, and Transpile every .BAS program found (skip 0xFD BSAVE binary sprites saved with .BAS extension)
            var basItems = expanded
                .Where(x => x.FileName.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase) && !IsBsaveBinary(x.Bytes))
                .ToList();

            if (basItems.Count == 0)
            {
                await ReportAsync(100, "Assets mounted", $"Mounted {expanded.Count} dependency file(s) to {targetDrive}:{vfs.CurrentDirectory}.", expanded.Count, expanded.Count, complete: true);
                return result;
            }

            for (int bIdx = 0; bIdx < basItems.Count; bIdx++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bas = basItems[bIdx];
                string upperName = bas.FileName.ToUpperInvariant();

                int parsePct = 65 + (int)(15.0 * (bIdx + 1) / basItems.Count);
                string detectedBinaryFormat = BinaryBasDecoder.DetectBinaryFormatLabel(bas.Bytes);
                if (!string.IsNullOrEmpty(detectedBinaryFormat))
                {
                    await ReportAsync(parsePct, "Decoding binary BAS tokens", $"Detected {detectedBinaryFormat} in {upperName} — decoding binary tokens to QBasic text...", bIdx + 1, basItems.Count);
                }
                else
                {
                    await ReportAsync(parsePct, "Parsing QBasic source", $"Decoding CP437 & building AST for {upperName}...", bIdx + 1, basItems.Count);
                }

                var (decodeRes, parsed) = await Task.Run(() =>
                {
                    var decRes = BinaryBasDecoder.DecodeBas(bas.Bytes);
                    var prog = QBasicParser.Parse(decRes.Text, upperName, new VfsBasSourceResolver(vfs));
                    return (decRes, prog);
                }, cancellationToken);

                if (decodeRes.WasDecodedFromBinary)
                {
                    await ReportAsync(parsePct + 1, "Decoding binary BAS tokens", $"Decoded {upperName} from {decodeRes.FormatLabel} ({bas.Bytes.Length:N0} B → {parsed.SourceLines.Length} text lines).", bIdx + 1, basItems.Count);
                    foreach (var w in decodeRes.Warnings)
                    {
                        result.Warnings.Add($"{upperName}: {w}");
                    }
                }

                int transpilePct = 82 + (int)(15.0 * (bIdx + 1) / basItems.Count);
                await ReportAsync(transpilePct, "Transpiling to .NET 8 C#", $"Generating C# implementation & line map for {upperName} ({parsed.SourceLines.Length} BAS lines)...", bIdx + 1, basItems.Count);

                var transpiled = await Task.Run(() => QBasicToCSharpTranspiler.Transpile(parsed), cancellationToken);

                string title = bas.Origin.StartsWith("ZIP", StringComparison.OrdinalIgnoreCase)
                    ? $"{Path.GetFileNameWithoutExtension(upperName)} ({bas.Origin})"
                    : $"{Path.GetFileNameWithoutExtension(upperName)} (Uploaded .BAS)";

                var converted = new ConvertedProgramEntry
                {
                    FileName = upperName,
                    Title = title,
                    SourceOrigin = bas.Origin,
                    DosPath = mountedPathsByItem[bas],
                    SourceCode = decodeRes.Text,
                    Program = parsed,
                    Transpiled = transpiled,
                    MountedAssetPaths = result.MountedAssetPaths.ToList(),
                    OriginalSourceBytes = bas.Bytes,
                    SourceZipFileName = bas.SourceZipFileName,
                    SourceZipBytes = bas.SourceZipBytes,
                    WasDecodedFromBinary = decodeRes.WasDecodedFromBinary,
                    BinaryFormatLabel = decodeRes.FormatLabel
                };

                result.ImportedPrograms.Add(converted);
            }

            // Pick best primary program (prefer root-level .BAS matching package name, else MAIN.BAS, else root-level with most statements)
            result.PrimaryProgram = SelectPrimaryProgram(result.ImportedPrograms, basItems);

            int depCount = expanded.Count - basItems.Count;
            string summary = $"Converted {result.PrimaryProgram.FileName} ({result.PrimaryProgram.Program.SourceLines.Length} BAS → {result.PrimaryProgram.Transpiled.CSharpLines.Length} C# lines)" +
                             (depCount > 0 ? $" + {depCount} asset(s)" : "");
            await ReportAsync(100, "Conversion complete", summary, expanded.Count, expanded.Count, complete: true);

            return result;
        }

        private static ConvertedProgramEntry SelectPrimaryProgram(List<ConvertedProgramEntry> programs, List<ExpandedItem> basItems)
        {
            if (programs.Count == 1) return programs[0];

            string pkgBase = basItems.FirstOrDefault()?.PackageBaseName ?? string.Empty;
            var byPkgName = programs.FirstOrDefault(p =>
                Path.GetFileNameWithoutExtension(p.FileName).Equals(pkgBase, StringComparison.OrdinalIgnoreCase));
            if (byPkgName != null) return byPkgName;

            var byMain = programs.FirstOrDefault(p =>
                p.FileName.Equals("MAIN.BAS", StringComparison.OrdinalIgnoreCase));
            if (byMain != null) return byMain;

            return programs
                .OrderByDescending(p => p.Program.MainStatements.Count)
                .ThenBy(p => p.DosPath.Count(c => c == '\\'))
                .First();
        }

        private static bool IsZipDirectoryEntry(string fullName) =>
            !string.IsNullOrWhiteSpace(fullName) && (fullName.EndsWith("/") || fullName.EndsWith("\\"));

        private static bool ShouldIgnoreZipDirectory(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return true;
            string norm = fullName.Replace('\\', '/');
            return norm.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ShouldIgnoreZipEntry(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return true;
            if (fullName.EndsWith("/") || fullName.EndsWith("\\")) return true;
            string norm = fullName.Replace('\\', '/');
            if (norm.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) return true;
            if (Path.GetFileName(norm).StartsWith("._", StringComparison.Ordinal)) return true;
            if (Path.GetFileName(norm).Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string SanitizeZipRelativePath(string fullName)
        {
            string norm = fullName.Replace('\\', '/');
            var safeParts = norm.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p != "." && p != "..")
                .ToArray();
            return string.Join("/", safeParts);
        }

        private static bool IsBsaveBinary(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 7 || bytes[0] != 0xFD) return false;
            int declaredLen = bytes[5] | (bytes[6] << 8);
            return declaredLen > 0 && declaredLen == bytes.Length - 7;
        }
    }
}
