using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using stoves3.basInt.csharp.core;

namespace stoves3.basInt.web.Services
{
    public sealed class BrowserDiagnostics
    {
        public string BrowserNameAndVersion { get; set; } = "Unknown";
        public string OperatingSystem { get; set; } = "Unknown";
        public string IncognitoOrPrivate { get; set; } = "Unknown";
        public string BrowserProfile { get; set; } = "Not exposed by browser APIs";
        public string Viewport { get; set; } = "Unknown";
        public string ZoomLevel { get; set; } = "Unknown";
        public string UserAgent { get; set; } = string.Empty;
    }

    public sealed class IssueAttachmentMeta
    {
        public string FileName { get; init; } = string.Empty;
        public string ContentType { get; init; } = string.Empty;
        public long ByteLength { get; init; }
        public bool IsImage { get; init; }
        public bool IsClipboardPaste { get; init; }
    }

    public sealed class IssueAttachmentValidationResult
    {
        public bool IsValid { get; init; }
        public bool IsImage { get; init; }
        public string ErrorMessage { get; init; }
    }

    public sealed class IssueUserInput
    {
        public string IssueType { get; set; } = "Bug Report";
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    public sealed class ZipArchiveSummary
    {
        public string FileName { get; init; } = string.Empty;
        public long ByteLength { get; init; }
        public string Sha256Hex { get; init; } = string.Empty;
        public List<string> Entries { get; init; } = new();
    }

    public sealed class IssueSectionItem
    {
        public int Priority { get; init; }
        public string Key { get; init; }
        public string Label { get; init; } = string.Empty;
        public string Heading { get; init; } = string.Empty;
        public string MarkdownContent { get; init; } = string.Empty;
        public bool HasContent { get; init; } = true;
    }

    public sealed class IssueSummaryBullet
    {
        public string Label { get; init; } = string.Empty;
        public string Status { get; init; } = "Included"; // Included, Truncated, Omitted, Attached, Summarized, None
        public string Detail { get; init; } = string.Empty;
    }

    public sealed class IssueDiagnosticsSnapshot
    {
        public DateTime CapturedUtc { get; init; } = DateTime.UtcNow;
        public BrowserDiagnostics Browser { get; init; } = new();
        public List<IssueSectionItem> Sections { get; init; } = new();
        public string CrtScreenshotDataUrl { get; init; }
        public string CrtScreenshotMimeType { get; init; }
        public byte[] CrtScreenshotBytes { get; init; }
        public bool HasSourceZip { get; init; }
        public string SourceZipFileName { get; init; }
        public long SourceZipByteLength { get; init; }
        public bool AttachSourceZipBytes { get; init; }
        public ZipArchiveSummary SourceZipSummary { get; init; }
        public string OriginalBasFileName { get; init; }
        public string OriginalBasSource { get; init; }
    }

    public sealed class UploadedIssueAttachment
    {
        public string FileName { get; init; } = string.Empty;
        public string OriginalFileName { get; init; }
        public string RepoPath { get; init; } = string.Empty;
        public string BlobUrl { get; init; } = string.Empty;
        public string RawUrl { get; init; } = string.Empty;
        public long ByteLength { get; init; }
        public bool IsImage { get; init; }
        public bool IsClipboardPaste { get; init; }
        public bool IsPrimaryBas { get; init; }
        public bool IsCrtScreenshot { get; init; }
        public bool IsSourceZip { get; init; }
    }

    public sealed class IssueReportBuildResult
    {
        public string Title { get; init; } = string.Empty;
        public List<string> Labels { get; init; } = new();
        public string UserMarkdownBlock { get; init; } = string.Empty;
        public string MarkdownBody { get; init; } = string.Empty;
        public int BodyUtf8Bytes { get; init; }
        public int MaxBodyBytes { get; init; } = IssueReportBuilder.MaxBodyBytes;
        public bool UserContentExceededLimit { get; init; }
        public bool BasOmittedFromBody { get; init; }
        public List<IssueSummaryBullet> SummaryBullets { get; init; } = new();
        public List<string> Warnings { get; init; } = new();
        public bool IncludeSourceZipInBundle { get; init; }
        public bool IncludeCrtScreenshotInBundle { get; init; }
        public string OriginalBasFileName { get; init; }
        public string OriginalBasSource { get; init; }
    }

    /// <summary>
    /// Collects runtime diagnostics in priority order, validates GitHub Issues attachment limits,
    /// and packs the Markdown report strictly within GitHub's 64 KB body limit (user input first).
    /// </summary>
    public static class IssueReportBuilder
    {
        public const string RepositorySlug = "stoves3/csharpBasInt";
        public const string AttachmentsBranch = "issue-attachments";
        public const long MaxImageBytes = 10L * 1024 * 1024;      // 10 MB per image
        public const long MaxOtherFileBytes = 25L * 1024 * 1024;  // 25 MB per zip/.gz/.tgz/other file
        public const int MaxBodyBytes = 64 * 1024;                // 64 KB UTF-8 body text

        public static string BuildAttachmentBlobUrl(string repoPath)
        {
            string escaped = EscapeRepoPath(repoPath);
            return $"https://github.com/{RepositorySlug}/blob/{AttachmentsBranch}/{escaped}";
        }

        public static string BuildAttachmentRawUrl(string repoPath)
        {
            // ?raw=true works for both public and private repositories when rendered in GitHub Issues Markdown
            return BuildAttachmentBlobUrl(repoPath) + "?raw=true";
        }

        private static string EscapeRepoPath(string repoPath)
        {
            var parts = (repoPath ?? string.Empty).Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            return string.Join("/", parts.Select(Uri.EscapeDataString));
        }

        private static bool IsSection(IssueSectionItem sec, string expectedKey, int legacyPriority)
        {
            if (!string.IsNullOrEmpty(sec.Key))
                return string.Equals(sec.Key, expectedKey, StringComparison.OrdinalIgnoreCase);
            return sec.Priority == legacyPriority;
        }

        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".gif", ".jpg", ".jpeg", ".svg", ".bmp", ".tif", ".tiff"
        };

        private static readonly HashSet<string> AllowedImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/png", "image/gif", "image/jpeg", "image/jpg", "image/svg+xml", "image/bmp", "image/x-ms-bmp", "image/tiff"
        };

        public static IssueAttachmentValidationResult ValidateAttachment(string fileName, string contentType, long byteLength)
        {
            string ext = Path.GetExtension(fileName ?? string.Empty);
            bool looksLikeImage = (!string.IsNullOrWhiteSpace(contentType) && contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                                  || (!string.IsNullOrEmpty(ext) && AllowedImageExtensions.Contains(ext));

            if (looksLikeImage)
            {
                bool extOk = !string.IsNullOrEmpty(ext) && AllowedImageExtensions.Contains(ext);
                bool mimeOk = !string.IsNullOrWhiteSpace(contentType) && AllowedImageMimeTypes.Contains(contentType);
                if (!extOk && !mimeOk)
                {
                    return new IssueAttachmentValidationResult
                    {
                        IsValid = false,
                        IsImage = true,
                        ErrorMessage = $"Unsupported image format for '{fileName}'. Allowed: PNG, GIF, JPEG, SVG, BMP, TIFF."
                    };
                }
                if (byteLength > MaxImageBytes)
                {
                    return new IssueAttachmentValidationResult
                    {
                        IsValid = false,
                        IsImage = true,
                        ErrorMessage = $"Image '{fileName}' ({FormatBytes(byteLength)}) exceeds GitHub's 10 MB image limit."
                    };
                }
                return new IssueAttachmentValidationResult { IsValid = true, IsImage = true };
            }

            if (byteLength > MaxOtherFileBytes)
            {
                return new IssueAttachmentValidationResult
                {
                    IsValid = false,
                    IsImage = false,
                    ErrorMessage = $"File '{fileName}' ({FormatBytes(byteLength)}) exceeds GitHub's 25 MB file limit."
                };
            }

            return new IssueAttachmentValidationResult { IsValid = true, IsImage = false };
        }

        public static ZipArchiveSummary SummarizeZipArchive(string zipFileName, byte[] zipBytes)
        {
            if (zipBytes == null || zipBytes.Length == 0)
            {
                return new ZipArchiveSummary { FileName = zipFileName ?? "package.zip", ByteLength = 0 };
            }

            string sha256 = Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();
            var entries = new List<string>();
            try
            {
                using var ms = new MemoryStream(zipBytes, writable: false);
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
                foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith("/", StringComparison.Ordinal))
                        continue;
                    entries.Add($"{entry.FullName} ({FormatBytes(entry.Length)})");
                }
            }
            catch (Exception ex)
            {
                entries.Add($"[Could not enumerate ZIP contents: {ex.Message}]");
            }

            return new ZipArchiveSummary
            {
                FileName = string.IsNullOrWhiteSpace(zipFileName) ? "package.zip" : zipFileName,
                ByteLength = zipBytes.Length,
                Sha256Hex = sha256,
                Entries = entries
            };
        }

        public static IssueDiagnosticsSnapshot CollectSnapshot(
            WebQBasicSession session,
            BrowserDiagnostics browser,
            string currentToastMessage,
            string crtScreenshotDataUrl,
            bool includeCrtScreenshot = true)
        {
            browser ??= new BrowserDiagnostics();
            var telemetry = session?.GetTelemetry();
            var entry = session?.ActiveCatalogEntry;
            var screen = session?.Screen;
            var config = session?.Config;
            var fs = session?.FileSystem;

            byte[] crtBytes = null;
            string crtMime = null;
            if (includeCrtScreenshot && !string.IsNullOrWhiteSpace(crtScreenshotDataUrl))
            {
                if (TryDecodeDataUrl(crtScreenshotDataUrl, out var decoded, out var mime))
                {
                    crtBytes = decoded;
                    crtMime = mime;
                }
            }

            var sections = new List<IssueSectionItem>();
            int p = 1;

            // 1. Browser info
            var browserSb = new StringBuilder();
            browserSb.AppendLine($"- **Browser:** {browser.BrowserNameAndVersion}");
            browserSb.AppendLine($"- **OS:** {browser.OperatingSystem}");
            browserSb.AppendLine($"- **Incognito / Private Window:** {browser.IncognitoOrPrivate}");
            browserSb.AppendLine($"- **Browser Profile:** {browser.BrowserProfile}");
            browserSb.AppendLine($"- **Viewport:** {browser.Viewport}");
            browserSb.Append($"- **Zoom Level:** {browser.ZoomLevel}");
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Label = "Browser & Viewport Info",
                Heading = "Browser Environment",
                MarkdownContent = browserSb.ToString()
            });

            // 2. Active BAS program + upload/zip origin + execution state
            string progName = entry?.FileName ?? session?.CurrentProgram?.Name ?? "None";
            bool isUploaded = entry != null && !string.Equals(entry.SourceOrigin, "Built-in", StringComparison.OrdinalIgnoreCase);
            bool inZip = session?.HasSourceZip == true;
            string execState = telemetry != null ? FormatStatus(telemetry.Status) : "UNKNOWN";
            var progSb = new StringBuilder();
            progSb.AppendLine($"- **Program:** `{progName}`");
            progSb.AppendLine($"- **Origin:** {(isUploaded ? $"Uploaded ({entry.SourceOrigin})" : "Built-in sample")}");
            progSb.AppendLine($"- **Part of ZIP:** {(inZip ? $"Yes (`{session.SourceZipFileName}`)" : "No")}");
            progSb.Append($"- **Execution State:** `{execState}`");
            if (telemetry != null && telemetry.CurrentBasLine > 0)
            {
                progSb.Append($" (BAS line {telemetry.CurrentBasLine}, C# line {telemetry.CurrentCSharpLine})");
            }
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Label = $"Active Program (`{progName}`, {execState})",
                Heading = "Active BAS Program",
                MarkdownContent = progSb.ToString()
            });

            // 3. Error message in toast/banner at top of screen
            var errParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(currentToastMessage))
                errParts.Add($"- **Top Toast Message:** {currentToastMessage.Trim()}");
            if (telemetry?.Status == ExecutionStatus.Error && !string.IsNullOrWhiteSpace(telemetry.ErrorMessage))
                errParts.Add($"- **Runtime Error Banner:** {telemetry.ErrorMessage.Trim()}");
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Key = "error",
                Label = errParts.Count > 0 ? "Top Toast / Runtime Error Banner" : "Top Toast / Error Banner (none active)",
                Heading = "Displayed Error / Toast Message",
                MarkdownContent = errParts.Count > 0 ? string.Join("\n", errParts) : "None currently displayed.",
                HasContent = errParts.Count > 0
            });

            // 4. Internals header: RAM, VRAM, MODE, OPS
            if (telemetry != null)
            {
                string headerStats =
                    $"- **RAM:** {telemetry.UsedConventionalBytes / 1024} / 640 KB\n" +
                    $"- **VRAM:** {telemetry.VideoRamUsedBytes / 1024} / {telemetry.VideoRamCapacityBytes / 1024} KB\n" +
                    $"- **MODE:** SCR {telemetry.ScreenMode} ({telemetry.BitDepthBpp}bpp)\n" +
                    $"- **OPS:** {telemetry.InstructionsExecuted:N0}";
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = "Internals Header (RAM, VRAM, MODE, OPS)",
                    Heading = "Virtual PC Header Stats",
                    MarkdownContent = headerStats
                });
            }

            // 5. Low file size image of CRT screen (without scanlines) - tracked as bundle attachment
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Key = "crt",
                Label = crtBytes != null ? $"CRT Screenshot (no scanlines, {FormatBytes(crtBytes.Length)})" : "CRT Screenshot (no scanlines)",
                Heading = "CRT Screen Snapshot (No Scanlines)",
                MarkdownContent = crtBytes != null
                    ? $"Captured clean scanline-free CRT screenshot (`crt-snapshot.{ExtensionForMime(crtMime)}`, {FormatBytes(crtBytes.Length)}). Included in the submission attachments bundle."
                    : (includeCrtScreenshot ? "No CRT screenshot was captured." : "Excluded by user."),
                HasContent = crtBytes != null
            });

            // 6. Current settings from CRT area
            if (config != null)
            {
                string crtSettings =
                    $"- **CPU Speed:** {config.ActiveCpu.Name}\n" +
                    $"- **Monitor / Adapter:** {config.ActiveMonitor.Name} ({config.ActiveMonitor.Adapter})\n" +
                    $"- **CRT Scale:** {session.ActiveCrtScaleLabel}\n" +
                    $"- **Real-Time SLEEP:** {(config.AuthenticSleepTiming ? "On" : "Off")}\n" +
                    $"- **Scanlines:** {(config.CrtScanlines ? "On" : "Off")}\n" +
                    $"- **PC Speaker:** {(config.PcSpeakerEnabled ? $"On ({(int)Math.Round(config.PcSpeakerVolume * 100)}%)" : "Off")}\n" +
                    $"- **Sound / MIDI:** {(config.SoundCardEnabled ? $"On ({(int)Math.Round(config.SoundCardVolume * 100)}%)" : "Off")}";
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = "CRT & Hardware Settings",
                    Heading = "CRT & Virtual Hardware Settings",
                    MarkdownContent = crtSettings
                });
            }

            // 7. Virtual PC Runtime Log
            List<RuntimeLogEntry> logs = new();
            if (session != null)
            {
                lock (session.Logs) logs = session.Logs.ToList();
            }
            string logText = logs.Count == 0
                ? "No runtime log entries."
                : "```text\n" + string.Join("\n", logs.Select(l => $"[{l.TimestampUtc:HH:mm:ss}] [{l.Category}] {l.Message}")) + "\n```";
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Label = $"VIRTUAL PC RUNTIME LOG ({logs.Count} entries)",
                Heading = "Virtual PC Runtime Log",
                MarkdownContent = logText,
                HasContent = logs.Count > 0
            });

            // 8. Live Variables & DGROUP + Call Stack
            if (telemetry != null)
            {
                var memSb = new StringBuilder();
                memSb.AppendLine($"**Call Stack ({telemetry.CallStack.Count} frames):**");
                if (telemetry.CallStack.Count == 0)
                {
                    memSb.AppendLine("- Program idle.");
                }
                else
                {
                    foreach (var f in telemetry.CallStack)
                        memSb.AppendLine($"- `{f.Kind} {f.ProcedureName}` — line {f.CurrentBasLine} (return: {f.ReturnBasLine})");
                }
                memSb.AppendLine();
                memSb.AppendLine($"**Live Variables & DGROUP ({telemetry.Variables.Count}):**");
                if (telemetry.Variables.Count == 0)
                {
                    memSb.AppendLine("- No active variables.");
                }
                else
                {
                    memSb.AppendLine("```text");
                    foreach (var v in telemetry.Variables)
                        memSb.AppendLine($"{v.Name} ({v.BasicType}, {v.Scope}, {v.VirtualOffset}) = {v.ValueDisplay}");
                    memSb.Append("```");
                }
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = $"Live Variables & DGROUP ({telemetry.Variables.Count}) + Call Stack ({telemetry.CallStack.Count})",
                    Heading = "Memory, Live Variables & Call Stack",
                    MarkdownContent = memSb.ToString(),
                    HasContent = telemetry.Variables.Count > 0 || telemetry.CallStack.Count > 0
                });
            }

            // 9. Video RAM & Text Area: graphics mode, VRAM allocation, page banks, text area registers
            if (telemetry != null)
            {
                double vramPct = telemetry.VideoRamCapacityBytes > 0
                    ? Math.Min(100.0, telemetry.VideoRamUsedBytes * 100.0 / telemetry.VideoRamCapacityBytes)
                    : 0;
                var vidSb = new StringBuilder();
                vidSb.AppendLine($"- **Graphics Mode:** SCREEN {telemetry.ScreenMode} ({(telemetry.IsGraphicsMode ? "Graphics" : "Text")}) — {telemetry.ScreenModeLabel}");
                vidSb.AppendLine($"- **Adapter:** {telemetry.VideoAdapterName} (Compatible: {(telemetry.IsAdapterCompatible ? "Yes" : $"No, requires {telemetry.RequiredAdapter}")})");
                vidSb.AppendLine($"- **Resolution / Depth:** {telemetry.PixelWidth}×{telemetry.PixelHeight} px, {telemetry.BitDepthBpp} bpp, {telemetry.SimultaneousColors:N0} colors (DAC: {telemetry.PaletteColors:N0})");
                vidSb.AppendLine($"- **VRAM Allocation ({telemetry.VideoSegmentAddress}):** {telemetry.VideoRamUsedBytes:N0} / {telemetry.VideoRamCapacityBytes:N0} B ({vramPct:F1}%)");
                vidSb.AppendLine($"- **Memory Layout:** {telemetry.VideoMemoryLayout}");
                vidSb.AppendLine($"- **Video Pages:** Active P{telemetry.ActivePage} / Visual P{telemetry.VisualPage} / Total {telemetry.TotalVideoPages} ({telemetry.BytesPerVideoPage:N0} B/page)");
                if (telemetry.TotalVideoPages > 1)
                {
                    string populated = telemetry.PopulatedVideoPages?.Count > 0
                        ? string.Join(", ", telemetry.PopulatedVideoPages.Select(pg => $"P{pg}"))
                        : "none";
                    vidSb.AppendLine($"- **Page Banks:** Populated [{populated}], PCOPY swaps: {telemetry.PageCopyCount}, Switches: {telemetry.PageSwitchCount}, Last PCOPY: {(string.IsNullOrEmpty(telemetry.LastPcopySummary) ? "None" : telemetry.LastPcopySummary)}");
                }
                vidSb.AppendLine("**Text Area, Character Grid & Registers:**");
                vidSb.AppendLine($"- **Grid:** {telemetry.TextColumns}×{telemetry.TextRows} ({telemetry.CharCellSize} cell), VIEW PRINT rows {telemetry.ViewPrintTop}..{telemetry.ViewPrintBottom}");
                vidSb.AppendLine($"- **Cursor:** Row {telemetry.CursorRow}, Col {telemetry.CursorCol} ({(telemetry.CursorVisible ? "Visible" : "Hidden")})");
                vidSb.AppendLine($"- **COLOR:** FG {telemetry.ForegroundColor} / BG {telemetry.BackgroundColor}{(telemetry.BlinkEnabled ? " (BLINK)" : "")}");
                vidSb.Append($"- **Populated Cells:** {telemetry.NonBlankCells} / {telemetry.TextColumns * telemetry.TextRows}");
                if (telemetry.IsGraphicsMode)
                    vidSb.Append($" | **Primitives Drawn:** {telemetry.GraphicsPrimitivesCount}");
                else
                    vidSb.Append($" | **Blinking Cells:** {telemetry.BlinkingCells}");

                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = "Video RAM, Page Banks & Text Area Registers",
                    Heading = "Video RAM & Text Area Registers",
                    MarkdownContent = vidSb.ToString()
                });
            }

            // 10. Original BAS code
            string basSource = entry?.SourceCode ?? session?.CurrentProgram?.SourceText ?? string.Empty;
            sections.Add(new IssueSectionItem
            {
                Priority = p++,
                Key = "bas",
                Label = $"Original BAS Code ({FormatBytes(Encoding.UTF8.GetByteCount(basSource))})",
                Heading = $"Original BAS Source (`{progName}`)",
                MarkdownContent = string.IsNullOrEmpty(basSource)
                    ? "No active BAS source."
                    : "```basic\n" + basSource + "\n```",
                HasContent = !string.IsNullOrEmpty(basSource)
            });

            // 11. Original uploaded ZIP (attach if <= 25 MB; otherwise name, contents list & SHA-256 hash)
            bool hasZip = session?.HasSourceZip == true && entry?.SourceZipBytes != null;
            bool attachZip = false;
            ZipArchiveSummary zipSummary = null;
            if (hasZip)
            {
                attachZip = entry.SourceZipBytes.Length <= MaxOtherFileBytes;
                zipSummary = SummarizeZipArchive(entry.SourceZipFileName, entry.SourceZipBytes);
                var zipSb = new StringBuilder();
                zipSb.AppendLine($"- **ZIP File:** `{zipSummary.FileName}` ({FormatBytes(zipSummary.ByteLength)})");
                zipSb.AppendLine($"- **SHA-256:** `{zipSummary.Sha256Hex}`");
                if (attachZip)
                {
                    zipSb.Append("- **Attachment:** Original ZIP is ≤ 25 MB and included in the submission attachments bundle.");
                }
                else
                {
                    zipSb.AppendLine("- **Attachment:** Exceeds 25 MB GitHub limit — metadata only.");
                    zipSb.AppendLine("**Contents:**");
                    zipSb.AppendLine("```text");
                    zipSb.AppendLine(string.Join("\n", zipSummary.Entries));
                    zipSb.Append("```");
                }
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Key = "zip",
                    Label = attachZip
                        ? $"Original ZIP (`{zipSummary.FileName}`, {FormatBytes(zipSummary.ByteLength)}, bundle)"
                        : $"Original ZIP Summary + SHA-256 (`{zipSummary.FileName}`, >25 MB)",
                    Heading = "Uploaded ZIP Package",
                    MarkdownContent = zipSb.ToString(),
                    HasContent = true
                });
            }

            // 12. Shell session transcript (if any commands were entered)
            bool hasShell = session?.ShellCommandHistory?.Count > 0;
            if (hasShell)
            {
                var shellLines = session.ShellTranscript ?? new List<string>();
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = $"Shell Session ({session.ShellCommandHistory.Count} command(s))",
                    Heading = "MS-DOS Shell Session",
                    MarkdownContent = "```text\n" + string.Join("\n", shellLines) + "\n```",
                    HasContent = true
                });
            }

            // 13. Disk Drives & OS: non-default drives, Active DOS Path, Directories, Open Files
            if (fs != null)
            {
                var drives = fs.GetDrives();
                var nonDefaultDrives = drives.Where(d => d.Letter != 'C').ToList();
                var dirs = fs.GetAllDirectories();
                var openFiles = telemetry?.OpenFileHandles ?? new List<OpenFileHandleInfo>();
                var diskSb = new StringBuilder();
                diskSb.AppendLine($"- **Active DOS Path:** `{fs.CurrentDrive}:{fs.CurrentDirectory}`");
                if (nonDefaultDrives.Count > 0)
                    diskSb.AppendLine($"- **Non-default Drives:** {string.Join(", ", nonDefaultDrives.Select(d => $"{d.Letter}: ({d.Label}, {d.DriveType})"))}");
                else
                    diskSb.AppendLine("- **Non-default Drives:** None");
                diskSb.AppendLine($"- **Directories ({dirs.Count}):** {(dirs.Count > 0 ? string.Join(", ", dirs.Select(d => $"`{d}`")) : "None")}");
                diskSb.Append($"- **Open Files ({openFiles.Count}):** {(openFiles.Count > 0 ? string.Join(", ", openFiles.Select(h => $"#{h.HandleNumber} `{h.DosPath}` ({h.Mode})")) : "None")}");
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = "Disk Drives & OS (Drives, Path, Dirs, Open Files)",
                    Heading = "Disk Drives & OS State",
                    MarkdownContent = diskSb.ToString()
                });
            }

            // 14. PC Speaker / MIDI & SFX captured info (if any)
            if (session != null)
            {
                List<SpeakerToneEvent> tones;
                lock (session.Speaker.RecentTones) { tones = session.Speaker.RecentTones.ToList(); }
                var audio = session.Memory.Audio;
                List<VirtualAudioHardware.AudioEventEntry> audioEvents;
                lock (audio.RecentAudioEvents) { audioEvents = audio.RecentAudioEvents.ToList(); }

                if (tones.Count > 0 || audioEvents.Count > 0 || audio.MidiStartCount > 0 || audio.PcmEventCount > 0)
                {
                    var audSb = new StringBuilder();
                    if (tones.Count > 0)
                    {
                        audSb.AppendLine($"**PC Speaker Tones ({tones.Count}):**");
                        audSb.AppendLine("```text");
                        foreach (var t in tones)
                            audSb.AppendLine($"{t.NoteLabel} | {(t.IsPause ? "REST" : $"{t.FrequencyHz:F1} Hz")} | {t.DurationMs} ms");
                        audSb.AppendLine("```");
                    }
                    if (audioEvents.Count > 0 || audio.MidiStartCount > 0 || audio.PcmEventCount > 0)
                    {
                        audSb.AppendLine($"**MIDI / SFX:** MIDI starts={audio.MidiStartCount}, Playing={audio.MidiPlaying}, Last source=`{audio.LastMidiSource ?? "—"}`, Addr=`{audio.MidiSongSegment:X4}:{audio.MidiSongOffset:X4}h`, PCM count={audio.PcmEventCount}, Bytes={audio.PcmBytesPlayed:N0}, Last rate={audio.LastSampleRate} Hz, DMA{audio.LastDmaChannel}@{audio.LastDmaPhysicalAddress:X5}h");
                        if (audioEvents.Count > 0)
                        {
                            audSb.AppendLine("```text");
                            foreach (var ev in audioEvents)
                                audSb.AppendLine($"{ev.Kind} {ev.Action} | src={ev.SourceLabel ?? "—"} | {ev.MemoryRef} | {ev.ChannelsOrFormat} | {ev.Detail} | {ev.DurationMs}ms");
                            audSb.Append("```");
                        }
                    }
                    sections.Add(new IssueSectionItem
                    {
                        Priority = p++,
                        Label = $"Audio (PC Speaker: {tones.Count}, MIDI/SFX: {audioEvents.Count})",
                        Heading = "PC Speaker / MIDI & SFX Info",
                        MarkdownContent = audSb.ToString().TrimEnd(),
                        HasContent = true
                    });
                }
            }

            // 15. Active color palette info
            if (telemetry != null && screen != null && config != null)
            {
                int palCount = telemetry.IsGraphicsMode && telemetry.PaletteColors >= 256
                    ? 256
                    : Math.Clamp(telemetry.SimultaneousColors, 2, 256);
                byte[] rgb = screen.SnapshotPaletteRgb(config);
                var palItems = new List<string>(palCount);
                for (int i = 0; i < palCount && (i * 3 + 2) < rgb.Length; i++)
                {
                    palItems.Add($"{i}:#{rgb[i * 3]:X2}{rgb[i * 3 + 1]:X2}{rgb[i * 3 + 2]:X2}");
                }
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = $"Active Color Palette ({palCount} colors)",
                    Heading = $"Active Color Palette ({palCount} colors)",
                    MarkdownContent = "```text\n" + string.Join(" ", palItems) + "\n```"
                });
            }

            // 16. Images & Sprite Buffers in Memory
            var images = session?.GetTrackedImages() ?? new List<TrackedImageInfo>();
            if (images.Count > 0)
            {
                var imgSb = new StringBuilder();
                imgSb.AppendLine("```text");
                foreach (var img in images)
                {
                    string name = !string.IsNullOrWhiteSpace(img.FileName) ? img.FileName
                                : !string.IsNullOrWhiteSpace(img.VariableName) ? img.VariableName
                                : img.Id;
                    string src = !string.IsNullOrWhiteSpace(img.SourceImageRef) ? $" src={img.SourceImageRef}" : "";
                    imgSb.AppendLine($"[{img.Method}] {name} | {img.Width}x{img.Height} | {img.ByteLength:N0} B | {img.MemoryAddress}{src}");
                }
                imgSb.Append("```");
                sections.Add(new IssueSectionItem
                {
                    Priority = p++,
                    Label = $"Images & Sprite Buffers ({images.Count})",
                    Heading = $"Images & Sprite Buffers in Memory ({images.Count})",
                    MarkdownContent = imgSb.ToString(),
                    HasContent = true
                });
            }

            return new IssueDiagnosticsSnapshot
            {
                CapturedUtc = DateTime.UtcNow,
                Browser = browser,
                Sections = sections,
                CrtScreenshotDataUrl = crtBytes != null ? crtScreenshotDataUrl : null,
                CrtScreenshotMimeType = crtMime,
                CrtScreenshotBytes = crtBytes,
                HasSourceZip = hasZip,
                SourceZipFileName = entry?.SourceZipFileName,
                SourceZipByteLength = entry?.SourceZipBytes?.Length ?? 0,
                AttachSourceZipBytes = attachZip,
                SourceZipSummary = zipSummary,
                OriginalBasFileName = progName,
                OriginalBasSource = basSource
            };
        }

        public static IssueReportBuildResult BuildReport(
            IssueUserInput userInput,
            IssueDiagnosticsSnapshot diagnostics,
            IReadOnlyList<IssueAttachmentMeta> userAttachments = null,
            bool omitBasCodeInBody = false,
            IReadOnlyList<UploadedIssueAttachment> uploadedAttachments = null)
        {
            userInput ??= new IssueUserInput();
            diagnostics ??= new IssueDiagnosticsSnapshot();
            userAttachments ??= Array.Empty<IssueAttachmentMeta>();

            var warnings = new List<string>();
            var bullets = new List<IssueSummaryBullet>();

            string typeLabel = string.IsNullOrWhiteSpace(userInput.IssueType) ? "Bug Report" : userInput.IssueType.Trim();
            string rawTitle = string.IsNullOrWhiteSpace(userInput.Title) ? $"[{typeLabel}] Issue report" : userInput.Title.Trim();
            string title = rawTitle.Length > 200 ? rawTitle.Substring(0, 200) : rawTitle;

            var labels = new List<string>();
            if (typeLabel.Contains("Suggestion", StringComparison.OrdinalIgnoreCase) || typeLabel.Contains("Feature", StringComparison.OrdinalIgnoreCase))
                labels.Add("enhancement");
            else
                labels.Add("bug");

            var uploadedBas = uploadedAttachments?.FirstOrDefault(a => a.IsPrimaryBas);
            var uploadedCrt = uploadedAttachments?.FirstOrDefault(a => a.IsCrtScreenshot);
            var uploadedZip = uploadedAttachments?.FirstOrDefault(a => a.IsSourceZip);
            var uploadedUserItems = uploadedAttachments?.Where(a => !a.IsPrimaryBas && !a.IsCrtScreenshot && !a.IsSourceZip).ToList();

            string descriptionText = string.IsNullOrWhiteSpace(userInput.Description)
                ? "_(No description provided)_"
                : userInput.Description.Trim();

            var inlineEmbeddedUploads = new HashSet<UploadedIssueAttachment>();
            if (!string.IsNullOrWhiteSpace(userInput.Description))
            {
                if (uploadedUserItems is { Count: > 0 })
                {
                    descriptionText = Regex.Replace(
                        descriptionText,
                        @"!\[(?<alt>[^\]]*)\]\(attachment:(?<name>[^)\r\n]+)\)",
                        match =>
                        {
                            string alt = match.Groups["alt"].Value;
                            string targetName = match.Groups["name"].Value.Trim();
                            var matched = uploadedUserItems.FirstOrDefault(a =>
                                a.IsImage &&
                                (string.Equals(a.FileName, targetName, StringComparison.OrdinalIgnoreCase) ||
                                 (!string.IsNullOrEmpty(a.OriginalFileName) && string.Equals(a.OriginalFileName, targetName, StringComparison.OrdinalIgnoreCase))));
                            if (matched == null) return match.Value;
                            inlineEmbeddedUploads.Add(matched);
                            string label = string.IsNullOrWhiteSpace(alt) ? matched.FileName : alt;
                            return $"![{label}]({matched.RawUrl})";
                        },
                        RegexOptions.CultureInvariant);
                }
                else
                {
                    descriptionText = Regex.Replace(
                        descriptionText,
                        @"!\[(?<alt>[^\]]*)\]\(attachment:(?<name>[^)\r\n]+)\)",
                        match =>
                        {
                            string targetName = match.Groups["name"].Value.Trim();
                            bool existsInUserAttachments = userAttachments.Any(a =>
                                a.IsImage && string.Equals(a.FileName, targetName, StringComparison.OrdinalIgnoreCase));
                            if (!existsInUserAttachments) return match.Value;
                            return $"_[Attached image: `{targetName}` — drag from bundle to display here]_";
                        },
                        RegexOptions.CultureInvariant);
                }
            }

            var userSb = new StringBuilder();
            userSb.AppendLine($"### {typeLabel}");
            userSb.AppendLine();
            userSb.AppendLine(descriptionText);

            if (uploadedUserItems is { Count: > 0 })
            {
                var remainingUserItems = uploadedUserItems.Where(a => !inlineEmbeddedUploads.Contains(a)).ToList();
                if (remainingUserItems.Count > 0)
                {
                    userSb.AppendLine();
                    userSb.AppendLine("#### User Attachments");
                    foreach (var a in remainingUserItems)
                    {
                        string kind = a.IsImage ? (a.IsClipboardPaste ? "pasted image" : "image") : "file";
                        if (a.IsImage)
                        {
                            userSb.AppendLine($"- [`{a.FileName}`]({a.BlobUrl}) ({kind}, {FormatBytes(a.ByteLength)})");
                            userSb.AppendLine();
                            userSb.AppendLine($"![{a.FileName}]({a.RawUrl})");
                        }
                        else
                        {
                            userSb.AppendLine($"- [`{a.FileName}`]({a.BlobUrl}) ([raw]({a.RawUrl}), {kind}, {FormatBytes(a.ByteLength)})");
                        }
                    }
                }
            }
            else if (userAttachments.Count > 0)
            {
                userSb.AppendLine();
                userSb.AppendLine("#### User Attachments");
                foreach (var a in userAttachments)
                {
                    string kind = a.IsImage ? (a.IsClipboardPaste ? "pasted image" : "image") : "file";
                    userSb.AppendLine($"- `{a.FileName}` ({kind}, {FormatBytes(a.ByteLength)})");
                }
            }

            string userBlock = userSb.ToString().TrimEnd();
            int userBytes = Encoding.UTF8.GetByteCount(userBlock);
            bool userExceeded = false;

            if (userBytes > MaxBodyBytes)
            {
                userExceeded = true;
                warnings.Add($"Your text ({FormatBytes(userBytes)}) exceeds GitHub's 64 KB limit. Please shorten your description.");
                userBlock = TruncateUtf8(userBlock, MaxBodyBytes - 64) + "\n\n_(Truncated to 64 KB limit)_";
            }

            var bodySb = new StringBuilder(userBlock);
            const string footerPrefix = "\n\n---\n_Submitted via csharpBasInt Studio Issue Reporter._";
            int footerBytes = Encoding.UTF8.GetByteCount(footerPrefix);

            int remaining = MaxBodyBytes - Encoding.UTF8.GetByteCount(bodySb.ToString()) - footerBytes;
            bool wroteDiagHeader = false;
            bool effectiveOmitBas = omitBasCodeInBody || uploadedBas != null;

            foreach (var sec in diagnostics.Sections.OrderBy(s => s.Priority))
            {
                bool isErrorSec = IsSection(sec, "error", 3);
                bool isCrtSec = IsSection(sec, "crt", 5);
                bool isBasSec = IsSection(sec, "bas", 10);
                bool isZipSec = IsSection(sec, "zip", 11);

                // When the primary BAS file is attached as a file, omit the raw BAS code block from the body
                // so the 64 KB budget goes to user content and diagnostics.
                if (isBasSec && effectiveOmitBas)
                {
                    if (!sec.HasContent && uploadedBas == null)
                    {
                        continue;
                    }
                    if (uploadedBas != null && !userExceeded)
                    {
                        string basLinkChunk = !wroteDiagHeader
                            ? $"\n\n---\n### Automatically Collected Diagnostics\n_Captured {diagnostics.CapturedUtc:yyyy-MM-dd HH:mm:ss} UTC_\n\n#### Primary BAS File\n- [`{uploadedBas.FileName}`]({uploadedBas.BlobUrl}) ([raw]({uploadedBas.RawUrl}), {FormatBytes(uploadedBas.ByteLength)}) — _attached; code omitted from body to preserve 64 KB budget._"
                            : $"\n\n#### Primary BAS File\n- [`{uploadedBas.FileName}`]({uploadedBas.BlobUrl}) ([raw]({uploadedBas.RawUrl}), {FormatBytes(uploadedBas.ByteLength)}) — _attached; code omitted from body to preserve 64 KB budget._";
                        int lb = Encoding.UTF8.GetByteCount(basLinkChunk);
                        if (lb <= remaining)
                        {
                            bodySb.Append(basLinkChunk);
                            remaining -= lb;
                            wroteDiagHeader = true;
                        }
                    }
                    long basByteLen = uploadedBas?.ByteLength ?? Encoding.UTF8.GetByteCount(diagnostics.OriginalBasSource ?? string.Empty);
                    bullets.Add(new IssueSummaryBullet
                    {
                        Label = $"Primary BAS File ({FormatBytes(basByteLen)})",
                        Status = "Attached",
                        Detail = "Attached as file link; code omitted from body to save 64 KB budget"
                    });
                    continue;
                }

                if (!sec.HasContent && !isErrorSec)
                {
                    // Still note optional empty items only if meaningful (CRT screenshot excluded/missing already shows cleanly).
                    if (isCrtSec)
                    {
                        bullets.Add(new IssueSummaryBullet { Label = sec.Label, Status = "None", Detail = sec.MarkdownContent });
                    }
                    continue;
                }

                if (userExceeded || remaining < 64)
                {
                    bullets.Add(new IssueSummaryBullet { Label = sec.Label, Status = "Omitted", Detail = "Skipped due to 64 KB limit" });
                    continue;
                }

                string content = sec.MarkdownContent ?? string.Empty;
                if (isCrtSec && uploadedCrt != null)
                {
                    content = $"![CRT Screenshot ({uploadedCrt.FileName})]({uploadedCrt.RawUrl})\n\n[`{uploadedCrt.FileName}`]({uploadedCrt.BlobUrl}) ({FormatBytes(uploadedCrt.ByteLength)}, no scanlines)";
                }
                else if (isZipSec && uploadedZip != null)
                {
                    content = content.Replace(
                        "included in the submission attachments bundle.",
                        $"attached at [`{uploadedZip.FileName}`]({uploadedZip.BlobUrl}) ([raw]({uploadedZip.RawUrl})).");
                }

                string headerChunk = !wroteDiagHeader
                    ? $"\n\n---\n### Automatically Collected Diagnostics\n_Captured {diagnostics.CapturedUtc:yyyy-MM-dd HH:mm:ss} UTC_\n\n#### {sec.Heading}\n"
                    : $"\n\n#### {sec.Heading}\n";

                int headerBytes = Encoding.UTF8.GetByteCount(headerChunk);
                int contentBytes = Encoding.UTF8.GetByteCount(content);

                if (headerBytes + contentBytes <= remaining)
                {
                    bodySb.Append(headerChunk);
                    bodySb.Append(content);
                    remaining -= (headerBytes + contentBytes);
                    wroteDiagHeader = true;
                    string status = isCrtSec && (uploadedCrt != null || diagnostics.CrtScreenshotBytes != null)
                        ? "Attached"
                        : (isZipSec && (uploadedZip != null || diagnostics.AttachSourceZipBytes)
                            ? "Attached"
                            : (isZipSec && diagnostics.HasSourceZip && !diagnostics.AttachSourceZipBytes
                                ? "Summarized"
                                : "Included"));
                    bullets.Add(new IssueSummaryBullet { Label = sec.Label, Status = status });
                }
                else
                {
                    int allowedForContent = remaining - headerBytes - 48;
                    if (allowedForContent > 80)
                    {
                        string truncated = TruncateUtf8ClosingCodeFence(content, allowedForContent);
                        string suffix = "\n_(truncated for 64 KB limit)_";
                        int added = headerBytes + Encoding.UTF8.GetByteCount(truncated + suffix);
                        if (added <= remaining)
                        {
                            bodySb.Append(headerChunk);
                            bodySb.Append(truncated);
                            bodySb.Append(suffix);
                            remaining -= added;
                            wroteDiagHeader = true;
                            bullets.Add(new IssueSummaryBullet { Label = sec.Label, Status = "Truncated", Detail = "Trimmed to fit 64 KB limit" });
                            warnings.Add($"Diagnostic section '{sec.Heading}' was truncated to stay under GitHub's 64 KB body limit.");
                            continue;
                        }
                    }
                    bullets.Add(new IssueSummaryBullet { Label = sec.Label, Status = "Omitted", Detail = "Exceeded remaining 64 KB budget" });
                    warnings.Add($"Diagnostic section '{sec.Heading}' was omitted to stay under GitHub's 64 KB body limit.");
                }
            }

            bodySb.Append(footerPrefix);
            string finalBody = bodySb.ToString();
            int finalBytes = Encoding.UTF8.GetByteCount(finalBody);
            if (finalBytes > MaxBodyBytes)
            {
                finalBody = TruncateUtf8ClosingCodeFence(finalBody, MaxBodyBytes);
                finalBytes = Encoding.UTF8.GetByteCount(finalBody);
            }

            return new IssueReportBuildResult
            {
                Title = title,
                Labels = labels,
                UserMarkdownBlock = userBlock,
                MarkdownBody = finalBody,
                BodyUtf8Bytes = finalBytes,
                MaxBodyBytes = MaxBodyBytes,
                UserContentExceededLimit = userExceeded,
                BasOmittedFromBody = effectiveOmitBas,
                SummaryBullets = bullets,
                Warnings = warnings,
                IncludeSourceZipInBundle = diagnostics.AttachSourceZipBytes,
                IncludeCrtScreenshotInBundle = diagnostics.CrtScreenshotBytes != null,
                OriginalBasFileName = diagnostics.OriginalBasFileName,
                OriginalBasSource = diagnostics.OriginalBasSource
            };
        }

        public static byte[] BuildAttachmentsBundleZip(
            byte[] crtScreenshotBytes,
            string crtScreenshotMime,
            string sourceZipFileName,
            byte[] sourceZipBytes,
            IReadOnlyList<(string FileName, byte[] Bytes)> userFiles,
            string originalBasFileName = null,
            string originalBasSource = null,
            string fullReportMarkdown = null)
        {
            bool hasBas = !string.IsNullOrEmpty(originalBasSource);
            bool hasFullMd = !string.IsNullOrEmpty(fullReportMarkdown);
            bool hasAny = (crtScreenshotBytes is { Length: > 0 })
                          || (sourceZipBytes is { Length: > 0 } && sourceZipBytes.Length <= MaxOtherFileBytes)
                          || (userFiles != null && userFiles.Any(f => f.Bytes is { Length: > 0 }))
                          || hasBas
                          || hasFullMd;
            if (!hasAny) return null;

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string UniqueName(string candidate)
            {
                string safe = Path.GetFileName(string.IsNullOrWhiteSpace(candidate) ? "attachment.bin" : candidate);
                if (usedNames.Add(safe)) return safe;
                string stem = Path.GetFileNameWithoutExtension(safe);
                string ext = Path.GetExtension(safe);
                int idx = 2;
                while (!usedNames.Add($"{stem}_{idx}{ext}")) idx++;
                return $"{stem}_{idx}{ext}";
            }

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                if (crtScreenshotBytes is { Length: > 0 })
                {
                    var e = zip.CreateEntry(UniqueName($"crt-snapshot.{ExtensionForMime(crtScreenshotMime)}"), CompressionLevel.Optimal);
                    using var s = e.Open();
                    s.Write(crtScreenshotBytes, 0, crtScreenshotBytes.Length);
                }

                if (hasBas)
                {
                    string basName = string.IsNullOrWhiteSpace(originalBasFileName) ? "PROGRAM.BAS" : originalBasFileName;
                    if (!basName.EndsWith(".BAS", StringComparison.OrdinalIgnoreCase)) basName += ".BAS";
                    var e = zip.CreateEntry(UniqueName(basName), CompressionLevel.Optimal);
                    using var s = e.Open();
                    byte[] basBytes = Encoding.UTF8.GetBytes(originalBasSource);
                    s.Write(basBytes, 0, basBytes.Length);
                }

                if (hasFullMd)
                {
                    var e = zip.CreateEntry(UniqueName("issue-report-full.md"), CompressionLevel.Optimal);
                    using var s = e.Open();
                    byte[] mdBytes = Encoding.UTF8.GetBytes(fullReportMarkdown);
                    s.Write(mdBytes, 0, mdBytes.Length);
                }

                if (sourceZipBytes is { Length: > 0 } && sourceZipBytes.Length <= MaxOtherFileBytes)
                {
                    var e = zip.CreateEntry(UniqueName(sourceZipFileName ?? "source-package.zip"), CompressionLevel.NoCompression);
                    using var s = e.Open();
                    s.Write(sourceZipBytes, 0, sourceZipBytes.Length);
                }

                if (userFiles != null)
                {
                    foreach (var f in userFiles)
                    {
                        if (f.Bytes == null || f.Bytes.Length == 0) continue;
                        var e = zip.CreateEntry(UniqueName(f.FileName), CompressionLevel.Optimal);
                        using var s = e.Open();
                        s.Write(f.Bytes, 0, f.Bytes.Length);
                    }
                }
            }
            return ms.ToArray();
        }

        public static string BuildPrefilledGitHubNewIssueUrl(
            string title,
            string markdownBody,
            IReadOnlyList<string> labels = null,
            string userMarkdownBlock = null,
            IssueDiagnosticsSnapshot snapshot = null)
        {
            const int MaxEncodedQueryChars = 7200;

            string encTitle = Uri.EscapeDataString(title ?? string.Empty);
            string labelsPart = string.Empty;
            if (labels != null)
            {
                var cleanLabels = labels.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).ToList();
                if (cleanLabels.Count > 0)
                {
                    labelsPart = "&labels=" + Uri.EscapeDataString(string.Join(",", cleanLabels));
                }
            }

            string baseUrl = $"https://github.com/{RepositorySlug}/issues/new?title={encTitle}{labelsPart}&body=";
            int maxEncodedBodyChars = Math.Max(400, MaxEncodedQueryChars - baseUrl.Length);

            string fullBody = markdownBody ?? string.Empty;
            string encFull = Uri.EscapeDataString(fullBody);
            if (encFull.Length <= maxEncodedBodyChars)
            {
                return baseUrl + encFull;
            }

            // Build a compact URL body that always prioritizes:
            // 1) User text, 2) Key runtime summary (program/state/browser/header/error), 3) Original BAS source (even if truncated)
            string footer = "\n\n_(Truncated to fit GitHub's pre-filled URL length limit. Full report & complete BAS file are included in Copy Full Markdown and the Attachments Bundle.)_";
            var sb = new StringBuilder();

            string userPart = !string.IsNullOrWhiteSpace(userMarkdownBlock)
                ? userMarkdownBlock.TrimEnd()
                : fullBody.Substring(0, Math.Min(fullBody.Length, 1200));

            // Keep user text bounded so BAS code still gets room when possible (unless user text itself is tiny)
            if (Uri.EscapeDataString(userPart + footer).Length > maxEncodedBodyChars)
            {
                userPart = TrimToEncodedLength(userPart, Math.Max(150, maxEncodedBodyChars - Uri.EscapeDataString(footer).Length));
                return baseUrl + Uri.EscapeDataString(userPart + footer);
            }

            sb.Append(userPart);

            if (snapshot != null)
            {
                // Add compact runtime metadata (priorities 1..4) so context stays intact
                var metaSb = new StringBuilder();
                metaSb.AppendLine("\n\n---\n### Key Diagnostics");
                foreach (var sec in snapshot.Sections.Where(s => s.Priority is 1 or 2 or 3 or 4 && s.HasContent).OrderBy(s => s.Priority))
                {
                    metaSb.AppendLine($"**{sec.Heading}:**");
                    metaSb.AppendLine(sec.MarkdownContent);
                }
                string metaCandidate = metaSb.ToString().TrimEnd();
                if (Uri.EscapeDataString(sb.ToString() + metaCandidate + footer).Length < maxEncodedBodyChars - 400)
                {
                    sb.Append(metaCandidate);
                }

                // Always reserve remaining space for Original BAS Source (full if it fits, else cleanly truncated with closed fence)
                if (!string.IsNullOrEmpty(snapshot.OriginalBasSource))
                {
                    string basName = string.IsNullOrWhiteSpace(snapshot.OriginalBasFileName) ? "PROGRAM.BAS" : snapshot.OriginalBasFileName;
                    string basHeader = $"\n\n#### Original BAS Source (`{basName}`)\n```basic\n";
                    string basClose = "\n```";
                    string basTruncClose = "\n' ... (truncated for URL limit)\n```";

                    int availForBas = maxEncodedBodyChars - Uri.EscapeDataString(sb.ToString() + footer).Length;
                    string fullBasSection = basHeader + snapshot.OriginalBasSource + basClose;
                    if (Uri.EscapeDataString(fullBasSection).Length <= availForBas)
                    {
                        sb.Append(fullBasSection);
                    }
                    else
                    {
                        int overhead = Uri.EscapeDataString(basHeader + basTruncClose).Length;
                        int availRawEnc = availForBas - overhead;
                        if (availRawEnc > 80)
                        {
                            string clippedBas = TrimToEncodedLength(snapshot.OriginalBasSource, availRawEnc);
                            // Prefer cutting at a newline boundary for clean BAS code
                            int lastNl = clippedBas.LastIndexOf('\n');
                            if (lastNl > clippedBas.Length / 2)
                            {
                                clippedBas = clippedBas.Substring(0, lastNl);
                            }
                            sb.Append(basHeader).Append(clippedBas).Append(basTruncClose);
                        }
                    }
                }
            }
            else
            {
                int availEnc = maxEncodedBodyChars - Uri.EscapeDataString(footer).Length;
                string clipped = TrimToEncodedLength(fullBody, availEnc);
                clipped = CloseOpenCodeFence(clipped);
                return baseUrl + Uri.EscapeDataString(clipped + footer);
            }

            string result = sb.ToString() + footer;
            return baseUrl + Uri.EscapeDataString(result);
        }

        private static string TrimToEncodedLength(string text, int maxEncodedLength)
        {
            if (string.IsNullOrEmpty(text) || maxEncodedLength <= 0) return string.Empty;
            if (Uri.EscapeDataString(text).Length <= maxEncodedLength) return text;

            int lo = 0;
            int hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                // Avoid splitting a UTF-16 surrogate pair
                if (mid < text.Length && char.IsLowSurrogate(text[mid])) mid--;
                if (mid <= lo) break;
                if (Uri.EscapeDataString(text.Substring(0, mid)).Length <= maxEncodedLength)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            return text.Substring(0, lo);
        }

        private static string CloseOpenCodeFence(string text)
        {
            int fenceCount = 0;
            int idx = 0;
            while ((idx = text.IndexOf("```", idx, StringComparison.Ordinal)) >= 0)
            {
                fenceCount++;
                idx += 3;
            }
            return (fenceCount & 1) == 1 ? text + "\n```" : text;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):F1} MB";
            if (bytes >= 1024L) return $"{bytes / 1024.0:F1} KB";
            return $"{bytes} B";
        }

        private static string FormatStatus(ExecutionStatus status) => status switch
        {
            ExecutionStatus.Ready => "READY",
            ExecutionStatus.Running => "RUNNING",
            ExecutionStatus.Paused => "PAUSED",
            ExecutionStatus.WaitingForInput => "AWAITING INPUT",
            ExecutionStatus.Completed => "HALTED (END)",
            ExecutionStatus.Error => "RUNTIME ERROR",
            _ => status.ToString().ToUpperInvariant()
        };

        private static string ExtensionForMime(string mime) => (mime ?? string.Empty).ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => "jpg",
            "image/gif" => "gif",
            "image/svg+xml" => "svg",
            "image/bmp" or "image/x-ms-bmp" => "bmp",
            "image/tiff" => "tiff",
            _ => "png"
        };

        private static bool TryDecodeDataUrl(string dataUrl, out byte[] bytes, out string mimeType)
        {
            bytes = null;
            mimeType = null;
            if (string.IsNullOrWhiteSpace(dataUrl) || !dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return false;
            int comma = dataUrl.IndexOf(',');
            if (comma <= 5) return false;
            string header = dataUrl.Substring(5, comma - 5);
            if (!header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return false;
            mimeType = header.Substring(0, header.Length - 7).Trim();
            try
            {
                bytes = Convert.FromBase64String(dataUrl.Substring(comma + 1));
                return bytes.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static string TruncateUtf8(string text, int maxBytes)
        {
            if (string.IsNullOrEmpty(text) || maxBytes <= 0) return string.Empty;
            var enc = Encoding.UTF8;
            if (enc.GetByteCount(text) <= maxBytes) return text;

            int len = 0;
            int bytes = 0;
            while (len < text.Length)
            {
                int charLen = char.IsHighSurrogate(text[len]) && len + 1 < text.Length && char.IsLowSurrogate(text[len + 1]) ? 2 : 1;
                int cb = enc.GetByteCount(text.AsSpan(len, charLen));
                if (bytes + cb > maxBytes) break;
                bytes += cb;
                len += charLen;
            }
            return text.Substring(0, len);
        }

        private static string TruncateUtf8ClosingCodeFence(string text, int maxBytes)
        {
            string trimmed = TruncateUtf8(text, Math.Max(0, maxBytes - 5));
            int fenceCount = 0;
            int idx = 0;
            while ((idx = trimmed.IndexOf("```", idx, StringComparison.Ordinal)) >= 0)
            {
                fenceCount++;
                idx += 3;
            }
            if ((fenceCount & 1) == 1)
            {
                trimmed += "\n```";
            }
            return trimmed;
        }
    }
}
