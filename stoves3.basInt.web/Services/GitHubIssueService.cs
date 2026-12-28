using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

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
        public string Message { get; init; } = string.Empty;
        public string MarkdownBody { get; init; } = string.Empty;
        public List<string> Warnings { get; init; } = new();
    }

    /// <summary>
    /// Submits prepared issues to stoves3/csharpBasInt on GitHub using an existing GH_TOKEN / GITHUB_TOKEN
    /// or authenticated gh CLI. Never logs or exposes credentials. Falls back cleanly to a pre-filled
    /// GitHub new-issue URL and downloadable attachment bundle when online submission is unavailable.
    /// </summary>
    public sealed class GitHubIssueService
    {
        private readonly ExportArchiveStore _exportStore;
        private readonly HttpClient _http;

        public GitHubIssueService(ExportArchiveStore exportStore)
        {
            _exportStore = exportStore;
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("csharpBasInt", "1.0"));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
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
            var warnings = new List<string>();

            if (userFiles != null)
            {
                foreach (var f in userFiles)
                {
                    var check = IssueReportBuilder.ValidateAttachment(f.FileName, f.ContentType, f.Bytes?.Length ?? 0);
                    if (!check.IsValid)
                    {
                        warnings.Add(check.ErrorMessage);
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
                }
            }

            var report = IssueReportBuilder.BuildReport(userInput, snapshot, metas);
            warnings.AddRange(report.Warnings);

            byte[] bundleBytes = IssueReportBuilder.BuildAttachmentsBundleZip(
                snapshot?.CrtScreenshotBytes,
                snapshot?.CrtScreenshotMimeType,
                snapshot?.SourceZipFileName,
                report.IncludeSourceZipInBundle ? sourceZipBytes : null,
                validFiles);

            string bundleUrl = null;
            string bundleFileName = null;
            if (bundleBytes is { Length: > 0 })
            {
                bundleFileName = $"csharpBasInt-issue-attachments-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip";
                string id = _exportStore.Store(bundleFileName, bundleBytes, "application/zip");
                bundleUrl = $"/api/export/{id}";
            }

            string fallbackUrl = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl(report.Title, report.MarkdownBody, report.Labels);

            // Attempt direct submission via GitHub REST API (if token env var present) or authenticated gh CLI.
            string apiError = null;
            var (ok, url, num, err) = await TryCreateViaGitHubAsync(report.Title, report.MarkdownBody, report.Labels, cancellationToken);
            if (ok)
            {
                string msg = bundleUrl != null
                    ? $"Created GitHub Issue #{num}. Download the attachments bundle below and drag it onto the issue to attach screenshots/files (GitHub's API doesn't accept direct binary uploads)."
                    : $"Created GitHub Issue #{num} on {IssueReportBuilder.RepositorySlug}.";
                return new GitHubIssueSubmissionResult
                {
                    SubmittedOnline = true,
                    IssueUrl = url,
                    IssueNumber = num,
                    FallbackNewIssueUrl = fallbackUrl,
                    BundleDownloadUrl = bundleUrl,
                    BundleFileName = bundleFileName,
                    BundleBytes = bundleBytes?.Length ?? 0,
                    Message = msg,
                    MarkdownBody = report.MarkdownBody,
                    Warnings = warnings
                };
            }
            apiError = err;

            string fallbackMsg = $"Direct GitHub API submission was unavailable ({apiError}). Use the pre-filled GitHub Issue link below (and download the attachments bundle if included).";
            return new GitHubIssueSubmissionResult
            {
                SubmittedOnline = false,
                FallbackNewIssueUrl = fallbackUrl,
                BundleDownloadUrl = bundleUrl,
                BundleFileName = bundleFileName,
                BundleBytes = bundleBytes?.Length ?? 0,
                Message = fallbackMsg,
                MarkdownBody = report.MarkdownBody,
                Warnings = warnings
            };
        }

        private async Task<(bool Ok, string Url, int? Number, string Error)> TryCreateViaGitHubAsync(
            string title,
            string body,
            IReadOnlyList<string> labels,
            CancellationToken cancellationToken)
        {
            string token = Environment.GetEnvironmentVariable("GITHUB_TOKEN")
                           ?? Environment.GetEnvironmentVariable("GH_TOKEN");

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
                        return (true, htmlUrl, number, null);
                    }
                    return (false, null, null, $"GitHub HTTP {(int)resp.StatusCode}");
                }
                catch (Exception ex)
                {
                    return (false, null, null, ex.Message);
                }
            }

            // Try authenticated `gh` CLI (uses ArgumentList so no shell interpolation).
            string tempBodyFile = Path.Combine(Path.GetTempPath(), $"csharpbasint-issue-{Guid.NewGuid():N}.md");
            try
            {
                await File.WriteAllTextAsync(tempBodyFile, body ?? string.Empty, new UTF8Encoding(false), cancellationToken);
                var psi = new ProcessStartInfo("gh")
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
                if (proc == null) return (false, null, null, "Could not start gh CLI.");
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
                    return (true, issueUrl, num, null);
                }
                return (false, null, null, string.IsNullOrWhiteSpace(stderr) ? $"gh exited {proc.ExitCode}" : stderr.Trim());
            }
            catch (Exception ex)
            {
                return (false, null, null, ex.Message);
            }
            finally
            {
                try { if (File.Exists(tempBodyFile)) File.Delete(tempBodyFile); } catch { }
            }
        }
    }
}
