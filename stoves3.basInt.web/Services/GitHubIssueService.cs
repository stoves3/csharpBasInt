using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace stoves3.basInt.web.Services
{
    public sealed class PendingIssueContext
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N");
        public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
        public IssueDiagnosticsSnapshot Snapshot { get; init; }
        public byte[] SourceZipBytes { get; init; }
        public Action<string> LogErrorCallback { get; init; }
    }

    public sealed class PendingIssueContextStore
    {
        private readonly ConcurrentDictionary<string, PendingIssueContext> _contexts = new();

        public string Save(PendingIssueContext context)
        {
            var cutoff = DateTime.UtcNow.AddMinutes(-30);
            foreach (var kv in _contexts)
            {
                if (kv.Value.CreatedUtc < cutoff) _contexts.TryRemove(kv.Key, out _);
            }
            _contexts[context.Id] = context;
            return context.Id;
        }

        public bool TryGet(string id, out PendingIssueContext context) => _contexts.TryGetValue(id, out context);
    }

    public sealed class GitHubIssueSubmissionResult
    {
        public bool SubmittedOnline { get; init; }
        public string IssueUrl { get; init; }
        public int? IssueNumber { get; init; }
        public string FallbackNewIssueUrl { get; init; }
        public string BundleDownloadUrl { get; init; }
        public string BundleFileName { get; init; }
        public long BundleBytes { get; init; }
        public int UploadedAttachmentsCount { get; init; }
        public string AttachmentsBranchUrl { get; init; }
        public string Message { get; init; } = string.Empty;
        public string MarkdownBody { get; init; } = string.Empty;
        public bool IsNotConfigured { get; init; }
        public List<string> Warnings { get; init; } = new();
    }

    /// <summary>
    /// Submits prepared issues to stoves3/csharpBasInt on GitHub using an existing GH_TOKEN / GITHUB_TOKEN
    /// (or IConfiguration GitHub:Token) or authenticated gh CLI. When a token with contents:write is present,
    /// uploads attachments atomically to the orphan 'issue-attachments' branch via the Git Data API and
    /// embeds/links them directly in the issue body (omitting inline primary BAS source to save the 64 KB budget).
    /// Never logs or exposes credentials. Falls back cleanly to a pre-filled GitHub new-issue URL and
    /// downloadable attachment bundle when online submission or attachment upload is unavailable.
    /// </summary>
    public sealed class GitHubIssueService
    {
        private readonly ExportArchiveStore _exportStore;
        private readonly IConfiguration _configuration;
        private readonly HttpClient _http;

        public GitHubIssueService(ExportArchiveStore exportStore, IConfiguration configuration = null)
        {
            _exportStore = exportStore;
            _configuration = configuration;
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("csharpBasInt", "1.0"));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        }

        public bool CanUploadAttachmentsDirect => !string.IsNullOrWhiteSpace(ResolveToken());

        private string ResolveToken()
        {
            string token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
            if (!string.IsNullOrWhiteSpace(token)) return token.Trim();

            token = Environment.GetEnvironmentVariable("GH_TOKEN");
            if (!string.IsNullOrWhiteSpace(token)) return token.Trim();

            if (_configuration != null)
            {
                token = _configuration["GitHub:Token"];
                if (!string.IsNullOrWhiteSpace(token)) return token.Trim();

                token = _configuration["GITHUB_TOKEN"];
                if (!string.IsNullOrWhiteSpace(token)) return token.Trim();

                token = _configuration["GH_TOKEN"];
                if (!string.IsNullOrWhiteSpace(token)) return token.Trim();
            }

            return null;
        }

        public async Task<GitHubIssueSubmissionResult> SubmitAsync(
            IssueUserInput userInput,
            IssueDiagnosticsSnapshot snapshot,
            byte[] sourceZipBytes,
            IReadOnlyList<(string FileName, string ContentType, byte[] Bytes, bool IsClipboard)> userFiles,
            CancellationToken cancellationToken = default)
        {
            var metas = new List<IssueAttachmentMeta>();
            var validFiles = new List<(string FileName, byte[] Bytes)>();
            var validationWarnings = new List<string>();
            var pendingUploads = new List<PendingUploadItem>();

            if (userFiles != null)
            {
                foreach (var f in userFiles)
                {
                    var check = IssueReportBuilder.ValidateAttachment(f.FileName, f.ContentType, f.Bytes?.Length ?? 0);
                    if (!check.IsValid)
                    {
                        validationWarnings.Add(check.ErrorMessage);
                        continue;
                    }
                    metas.Add(new IssueAttachmentMeta
                    {
                        FileName = f.FileName,
                        ContentType = f.ContentType,
                        ByteLength = f.Bytes.Length,
                        IsImage = check.IsImage,
                        IsClipboardPaste = f.IsClipboard
                    });
                    validFiles.Add((f.FileName, f.Bytes));
                    pendingUploads.Add(new PendingUploadItem
                    {
                        RawFileName = f.FileName,
                        Bytes = f.Bytes,
                        IsImage = check.IsImage,
                        IsClipboardPaste = f.IsClipboard
                    });
                }
            }

            // Build initial report (inline BAS) to determine whether source ZIP qualifies for attachment (<= 25 MB).
            var report = IssueReportBuilder.BuildReport(userInput, snapshot, metas);

            if (snapshot?.CrtScreenshotBytes is { Length: > 0 })
            {
                string ext = ExtensionForMime(snapshot.CrtScreenshotMimeType);
                pendingUploads.Add(new PendingUploadItem
                {
                    RawFileName = $"crt-snapshot.{ext}",
                    Bytes = snapshot.CrtScreenshotBytes,
                    IsImage = true,
                    IsCrtScreenshot = true
                });
            }

            if (!string.IsNullOrEmpty(snapshot?.OriginalBasSource))
            {
                string basName = string.IsNullOrWhiteSpace(snapshot.OriginalBasFileName)
                    ? "program.bas"
                    : snapshot.OriginalBasFileName;
                if (!basName.EndsWith(".bas", StringComparison.OrdinalIgnoreCase) &&
                    !basName.EndsWith(".bi", StringComparison.OrdinalIgnoreCase))
                {
                    basName += ".bas";
                }
                pendingUploads.Add(new PendingUploadItem
                {
                    RawFileName = basName,
                    Bytes = Encoding.UTF8.GetBytes(snapshot.OriginalBasSource),
                    IsImage = false,
                    IsPrimaryBas = true
                });
            }

            if (report.IncludeSourceZipInBundle && sourceZipBytes is { Length: > 0 })
            {
                string zipName = string.IsNullOrWhiteSpace(snapshot?.SourceZipFileName)
                    ? "source-bundle.zip"
                    : snapshot.SourceZipFileName;
                pendingUploads.Add(new PendingUploadItem
                {
                    RawFileName = zipName,
                    Bytes = sourceZipBytes,
                    IsImage = false,
                    IsSourceZip = true
                });
            }

            var uploadedAttachments = new List<UploadedIssueAttachment>();
            string attachmentsFolderUrl = null;
            var uploadWarnings = new List<string>();
            string token = ResolveToken();

            if (!string.IsNullOrWhiteSpace(token) && pendingUploads.Count > 0)
            {
                var uploadRes = await UploadAttachmentsToBranchAsync(
                    report.Title,
                    token,
                    pendingUploads,
                    cancellationToken);

                if (uploadRes.Ok)
                {
                    uploadedAttachments = uploadRes.Uploaded;
                    attachmentsFolderUrl = uploadRes.FolderUrl;
                    bool hasUploadedBas = uploadedAttachments.Any(a => a.IsPrimaryBas);
                    report = IssueReportBuilder.BuildReport(
                        userInput,
                        snapshot,
                        metas,
                        omitBasCodeInBody: hasUploadedBas,
                        uploadedAttachments: uploadedAttachments);
                }
                else
                {
                    uploadWarnings.Add($"Automatic attachment upload failed ({uploadRes.Error}); fell back to inline report and downloadable bundle.");
                }
            }

            var warnings = new List<string>(validationWarnings);
            warnings.AddRange(uploadWarnings);
            warnings.AddRange(report.Warnings);

            string fallbackUrl = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl(
                report.Title,
                report.MarkdownBody,
                report.Labels,
                report.UserMarkdownBlock,
                snapshot);

            // Attempt direct submission via GitHub REST API (if token present) or authenticated gh CLI.
            var (ok, url, num, err, notConfigured) = await TryCreateViaGitHubAsync(
                report.Title,
                report.MarkdownBody,
                report.Labels,
                token,
                cancellationToken);

            bool allUploadedDirectly = ok && uploadedAttachments.Count > 0;
            byte[] bundleBytes = allUploadedDirectly
                ? null
                : IssueReportBuilder.BuildAttachmentsBundleZip(
                    snapshot?.CrtScreenshotBytes,
                    snapshot?.CrtScreenshotMimeType,
                    snapshot?.SourceZipFileName,
                    report.IncludeSourceZipInBundle ? sourceZipBytes : null,
                    validFiles,
                    originalBasFileName: ok ? null : report.OriginalBasFileName,
                    originalBasSource: ok ? null : report.OriginalBasSource,
                    fullReportMarkdown: ok ? null : report.MarkdownBody);

            string bundleUrl = null;
            string bundleFileName = null;
            if (bundleBytes is { Length: > 0 })
            {
                bundleFileName = $"csharpBasInt-issue-attachments-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip";
                string id = _exportStore.Store(bundleFileName, bundleBytes, "application/zip");
                bundleUrl = $"/api/export/{id}";
            }

            if (ok)
            {
                string msg;
                if (allUploadedDirectly)
                {
                    bool basAttached = uploadedAttachments.Any(a => a.IsPrimaryBas);
                    msg = basAttached
                        ? $"Created GitHub Issue #{num} on {IssueReportBuilder.RepositorySlug} with {uploadedAttachments.Count} attachment(s) embedded/linked from '{IssueReportBuilder.AttachmentsBranch}' (primary BAS code omitted from body to preserve 64 KB budget)."
                        : $"Created GitHub Issue #{num} on {IssueReportBuilder.RepositorySlug} with {uploadedAttachments.Count} attachment(s) embedded/linked from '{IssueReportBuilder.AttachmentsBranch}'.";
                }
                else if (bundleUrl != null)
                {
                    msg = $"Created GitHub Issue #{num}. Download the attachments bundle below and drag it onto the issue to attach screenshots/files.";
                }
                else
                {
                    msg = $"Created GitHub Issue #{num} on {IssueReportBuilder.RepositorySlug}.";
                }

                return new GitHubIssueSubmissionResult
                {
                    SubmittedOnline = true,
                    IssueUrl = url,
                    IssueNumber = num,
                    FallbackNewIssueUrl = fallbackUrl,
                    BundleDownloadUrl = bundleUrl,
                    BundleFileName = bundleFileName,
                    BundleBytes = bundleBytes?.Length ?? 0,
                    UploadedAttachmentsCount = uploadedAttachments.Count,
                    AttachmentsBranchUrl = attachmentsFolderUrl,
                    Message = msg,
                    MarkdownBody = report.MarkdownBody,
                    IsNotConfigured = false,
                    Warnings = warnings
                };
            }

            string fallbackMsg = notConfigured
                ? "Direct GitHub submission is not configured on this host (set GITHUB_TOKEN/GH_TOKEN or install & sign in to the GitHub CLI 'gh'). Use the pre-filled GitHub Issue link below, click 'Copy Full Markdown', or download the bundle (includes full .BAS & diagnostics)."
                : $"Direct GitHub API submission was unavailable ({err}). Use the pre-filled GitHub Issue link below, click 'Copy Full Markdown', or download the bundle (includes full .BAS & diagnostics).";
            return new GitHubIssueSubmissionResult
            {
                SubmittedOnline = false,
                FallbackNewIssueUrl = fallbackUrl,
                BundleDownloadUrl = bundleUrl,
                BundleFileName = bundleFileName,
                BundleBytes = bundleBytes?.Length ?? 0,
                UploadedAttachmentsCount = uploadedAttachments.Count,
                AttachmentsBranchUrl = attachmentsFolderUrl,
                Message = fallbackMsg,
                MarkdownBody = report.MarkdownBody,
                IsNotConfigured = notConfigured,
                Warnings = warnings
            };
        }

        public static string FindGhExecutable()
        {
            string[] names = OperatingSystem.IsWindows()
                ? new[] { "gh.exe", "gh.cmd", "gh" }
                : new[] { "gh" };

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            char sep = OperatingSystem.IsWindows() ? ';' : ':';
            foreach (string rawDir in pathEnv.Split(sep, StringSplitOptions.RemoveEmptyEntries))
            {
                string dir = rawDir.Trim().Trim('"');
                if (string.IsNullOrEmpty(dir)) continue;
                foreach (string name in names)
                {
                    try
                    {
                        string candidate = Path.Combine(dir, name);
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch { }
                }
            }

            if (OperatingSystem.IsWindows())
            {
                string[] commonDirs =
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "GitHub CLI"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GitHub CLI")
                };
                foreach (string dir in commonDirs)
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string candidate = Path.Combine(dir, "gh.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }

            return null;
        }

        private sealed class PendingUploadItem
        {
            public string RawFileName { get; init; } = string.Empty;
            public byte[] Bytes { get; init; } = Array.Empty<byte>();
            public bool IsImage { get; init; }
            public bool IsClipboardPaste { get; init; }
            public bool IsPrimaryBas { get; init; }
            public bool IsCrtScreenshot { get; init; }
            public bool IsSourceZip { get; init; }
        }

        private async Task<(bool Ok, List<UploadedIssueAttachment> Uploaded, string FolderUrl, string Error)> UploadAttachmentsToBranchAsync(
            string issueTitle,
            string token,
            IReadOnlyList<PendingUploadItem> items,
            CancellationToken cancellationToken)
        {
            string apiBase = $"https://api.github.com/repos/{IssueReportBuilder.RepositorySlug}";
            string folder = $"issues/{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}";
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string MakeUniqueSafeName(string raw)
            {
                string safe = SanitizeAttachmentFileName(raw);
                if (usedNames.Add(safe)) return safe;
                string stem = Path.GetFileNameWithoutExtension(safe);
                string ext = Path.GetExtension(safe);
                int idx = 2;
                while (true)
                {
                    string candidate = $"{stem}-{idx}{ext}";
                    if (usedNames.Add(candidate)) return candidate;
                    idx++;
                }
            }

            try
            {
                // 1. Upload every attachment as a Git blob (reused across any ref-update retry).
                var staged = new List<(PendingUploadItem Item, string SafeName, string RepoPath, string BlobSha)>(items.Count);
                foreach (var item in items)
                {
                    string safeName = MakeUniqueSafeName(item.RawFileName);
                    string repoPath = $"{folder}/{safeName}";

                    using var blobReq = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}/git/blobs");
                    blobReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    string blobPayload = JsonSerializer.Serialize(new
                    {
                        content = Convert.ToBase64String(item.Bytes),
                        encoding = "base64"
                    });
                    blobReq.Content = new StringContent(blobPayload, Encoding.UTF8, "application/json");
                    using var blobResp = await _http.SendAsync(blobReq, cancellationToken);
                    if (!blobResp.IsSuccessStatusCode)
                    {
                        return (false, null, null, $"blob upload HTTP {(int)blobResp.StatusCode} for {safeName}");
                    }
                    using var blobDoc = JsonDocument.Parse(await blobResp.Content.ReadAsStringAsync(cancellationToken));
                    string blobSha = blobDoc.RootElement.GetProperty("sha").GetString();
                    staged.Add((item, safeName, repoPath, blobSha));
                }

                // 2. Attach all blobs in one atomic commit on the orphan issue-attachments branch.
                string shortTitle = string.IsNullOrWhiteSpace(issueTitle)
                    ? "Issue report"
                    : (issueTitle.Length > 72 ? issueTitle[..72] : issueTitle);
                string commitMsg = $"Issue attachments: {shortTitle}";

                var treeEntries = staged.Select(s => new
                {
                    path = s.RepoPath,
                    mode = "100644",
                    type = "blob",
                    sha = s.BlobSha
                }).ToList();

                string lastError = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var (refOk, parentCommitSha, baseTreeSha, refErr) = await TryGetBranchHeadAsync(apiBase, token, cancellationToken);
                    if (!refOk)
                    {
                        return (false, null, null, refErr);
                    }

                    object treeBody = baseTreeSha != null
                        ? new { base_tree = baseTreeSha, tree = treeEntries }
                        : new { tree = treeEntries };

                    using var treeReq = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}/git/trees");
                    treeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    treeReq.Content = new StringContent(JsonSerializer.Serialize(treeBody), Encoding.UTF8, "application/json");
                    using var treeResp = await _http.SendAsync(treeReq, cancellationToken);
                    if (!treeResp.IsSuccessStatusCode)
                    {
                        return (false, null, null, $"tree creation HTTP {(int)treeResp.StatusCode}");
                    }
                    using var treeDoc = JsonDocument.Parse(await treeResp.Content.ReadAsStringAsync(cancellationToken));
                    string newTreeSha = treeDoc.RootElement.GetProperty("sha").GetString();

                    object commitBody = new
                    {
                        message = commitMsg,
                        tree = newTreeSha,
                        parents = parentCommitSha != null ? new[] { parentCommitSha } : Array.Empty<string>()
                    };

                    using var commitReq = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}/git/commits");
                    commitReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    commitReq.Content = new StringContent(JsonSerializer.Serialize(commitBody), Encoding.UTF8, "application/json");
                    using var commitResp = await _http.SendAsync(commitReq, cancellationToken);
                    if (!commitResp.IsSuccessStatusCode)
                    {
                        return (false, null, null, $"commit creation HTTP {(int)commitResp.StatusCode}");
                    }
                    using var commitDoc = JsonDocument.Parse(await commitResp.Content.ReadAsStringAsync(cancellationToken));
                    string newCommitSha = commitDoc.RootElement.GetProperty("sha").GetString();

                    HttpResponseMessage updateResp;
                    if (parentCommitSha == null)
                    {
                        using var createRefReq = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}/git/refs");
                        createRefReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                        createRefReq.Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            @ref = $"refs/heads/{IssueReportBuilder.AttachmentsBranch}",
                            sha = newCommitSha
                        }), Encoding.UTF8, "application/json");
                        updateResp = await _http.SendAsync(createRefReq, cancellationToken);
                    }
                    else
                    {
                        using var patchRefReq = new HttpRequestMessage(
                            HttpMethod.Patch,
                            $"{apiBase}/git/refs/heads/{IssueReportBuilder.AttachmentsBranch}");
                        patchRefReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                        patchRefReq.Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            sha = newCommitSha,
                            force = false
                        }), Encoding.UTF8, "application/json");
                        updateResp = await _http.SendAsync(patchRefReq, cancellationToken);
                    }

                    using (updateResp)
                    {
                        if (updateResp.IsSuccessStatusCode)
                        {
                            var uploaded = staged.Select(s => new UploadedIssueAttachment
                            {
                                FileName = s.SafeName,
                                OriginalFileName = s.Item.RawFileName,
                                RepoPath = s.RepoPath,
                                BlobUrl = IssueReportBuilder.BuildAttachmentBlobUrl(s.RepoPath),
                                RawUrl = IssueReportBuilder.BuildAttachmentRawUrl(s.RepoPath),
                                ByteLength = s.Item.Bytes.Length,
                                IsImage = s.Item.IsImage,
                                IsClipboardPaste = s.Item.IsClipboardPaste,
                                IsPrimaryBas = s.Item.IsPrimaryBas,
                                IsCrtScreenshot = s.Item.IsCrtScreenshot,
                                IsSourceZip = s.Item.IsSourceZip
                            }).ToList();

                            string folderUrl = $"https://github.com/{IssueReportBuilder.RepositorySlug}/tree/{IssueReportBuilder.AttachmentsBranch}/{folder}";
                            return (true, uploaded, folderUrl, null);
                        }

                        lastError = $"ref update HTTP {(int)updateResp.StatusCode}";
                        if (updateResp.StatusCode == HttpStatusCode.UnprocessableEntity && attempt == 0)
                        {
                            // Retry once on concurrent branch creation or non-fast-forward race.
                            continue;
                        }
                        return (false, null, null, lastError);
                    }
                }

                return (false, null, null, lastError ?? "ref update failed");
            }
            catch (Exception ex)
            {
                return (false, null, null, ex.Message);
            }
        }

        private async Task<(bool Ok, string ParentCommitSha, string BaseTreeSha, string Error)> TryGetBranchHeadAsync(
            string apiBase,
            string token,
            CancellationToken cancellationToken)
        {
            using var refReq = new HttpRequestMessage(
                HttpMethod.Get,
                $"{apiBase}/git/ref/heads/{IssueReportBuilder.AttachmentsBranch}");
            refReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var refResp = await _http.SendAsync(refReq, cancellationToken);

            if (refResp.StatusCode == HttpStatusCode.NotFound)
            {
                return (true, null, null, null);
            }
            if (!refResp.IsSuccessStatusCode)
            {
                return (false, null, null, $"branch lookup HTTP {(int)refResp.StatusCode}");
            }

            using var refDoc = JsonDocument.Parse(await refResp.Content.ReadAsStringAsync(cancellationToken));
            string commitSha = refDoc.RootElement.GetProperty("object").GetProperty("sha").GetString();

            using var commitReq = new HttpRequestMessage(HttpMethod.Get, $"{apiBase}/git/commits/{commitSha}");
            commitReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var commitResp = await _http.SendAsync(commitReq, cancellationToken);
            if (!commitResp.IsSuccessStatusCode)
            {
                return (false, null, null, $"head commit lookup HTTP {(int)commitResp.StatusCode}");
            }
            using var commitDoc = JsonDocument.Parse(await commitResp.Content.ReadAsStringAsync(cancellationToken));
            string treeSha = commitDoc.RootElement.GetProperty("tree").GetProperty("sha").GetString();
            return (true, commitSha, treeSha, null);
        }

        private static string SanitizeAttachmentFileName(string rawName)
        {
            string name = Path.GetFileName((rawName ?? string.Empty).Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(name)) return "attachment.bin";

            var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', '#', '%', '?', ':', '*', '"', '<', '>', '|' };
            var sb = new StringBuilder(name.Length);
            foreach (char ch in name)
            {
                sb.Append(invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch);
            }
            string cleaned = sb.ToString().Trim().Trim('.');
            if (string.IsNullOrWhiteSpace(cleaned)) return "attachment.bin";

            if (cleaned.Length > 120)
            {
                string ext = Path.GetExtension(cleaned);
                if (ext.Length > 16) ext = ext[..16];
                string stem = Path.GetFileNameWithoutExtension(cleaned);
                int maxStem = Math.Max(1, 120 - ext.Length);
                cleaned = stem[..Math.Min(stem.Length, maxStem)] + ext;
            }
            return cleaned;
        }

        private static string ExtensionForMime(string mime) => (mime ?? string.Empty).ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => "jpg",
            "image/gif" => "gif",
            "image/svg+xml" => "svg",
            "image/bmp" or "image/x-ms-bmp" => "bmp",
            "image/tiff" => "tiff",
            _ => "png"
        };

        private async Task<(bool Ok, string Url, int? Number, string Error, bool NotConfigured)> TryCreateViaGitHubAsync(
            string title,
            string body,
            IReadOnlyList<string> labels,
            string token,
            CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Post, $"https://api.github.com/repos/{IssueReportBuilder.RepositorySlug}/issues");
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    string payload = JsonSerializer.Serialize(new { title, body, labels });
                    req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    using var resp = await _http.SendAsync(req, cancellationToken);
                    if (resp.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken));
                        string htmlUrl = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() : null;
                        int? number = doc.RootElement.TryGetProperty("number", out var n) && n.TryGetInt32(out int numVal) ? numVal : null;
                        return (true, htmlUrl, number, null, false);
                    }
                    return (false, null, null, $"GitHub HTTP {(int)resp.StatusCode}", false);
                }
                catch (Exception ex)
                {
                    return (false, null, null, ex.Message, false);
                }
            }

            string ghPath = FindGhExecutable();
            if (string.IsNullOrEmpty(ghPath))
            {
                return (false, null, null, "GitHub CLI 'gh' not found and GITHUB_TOKEN/GH_TOKEN not set.", true);
            }

            // Try authenticated `gh` CLI (uses ArgumentList so no shell interpolation).
            string tempBodyFile = Path.Combine(Path.GetTempPath(), $"csharpbasint-issue-{Guid.NewGuid():N}.md");
            try
            {
                await File.WriteAllTextAsync(tempBodyFile, body ?? string.Empty, new UTF8Encoding(false), cancellationToken);
                var psi = new ProcessStartInfo(ghPath)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("issue");
                psi.ArgumentList.Add("create");
                psi.ArgumentList.Add("--repo");
                psi.ArgumentList.Add(IssueReportBuilder.RepositorySlug);
                psi.ArgumentList.Add("--title");
                psi.ArgumentList.Add(title ?? "Issue report");
                psi.ArgumentList.Add("--body-file");
                psi.ArgumentList.Add(tempBodyFile);
                if (labels != null)
                {
                    foreach (var lbl in labels)
                    {
                        psi.ArgumentList.Add("--label");
                        psi.ArgumentList.Add(lbl);
                    }
                }

                using var proc = Process.Start(psi);
                if (proc == null) return (false, null, null, "Could not start gh CLI.", true);
                string stdout = await proc.StandardOutput.ReadToEndAsync(cancellationToken);
                string stderr = await proc.StandardError.ReadToEndAsync(cancellationToken);
                await proc.WaitForExitAsync(cancellationToken);

                if (proc.ExitCode == 0)
                {
                    string issueUrl = stdout.Trim().Split('\n')[0].Trim();
                    int? num = null;
                    int lastSlash = issueUrl.LastIndexOf('/');
                    if (lastSlash >= 0 && int.TryParse(issueUrl.Substring(lastSlash + 1), out int parsedNum))
                        num = parsedNum;
                    return (true, issueUrl, num, null, false);
                }
                return (false, null, null, string.IsNullOrWhiteSpace(stderr) ? $"gh exited {proc.ExitCode}" : stderr.Trim(), false);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return (false, null, null, "GitHub CLI 'gh' could not be executed.", true);
            }
            catch (Exception ex)
            {
                return (false, null, null, ex.Message, false);
            }
            finally
            {
                try { if (File.Exists(tempBodyFile)) File.Delete(tempBodyFile); } catch { }
            }
        }
    }
}
