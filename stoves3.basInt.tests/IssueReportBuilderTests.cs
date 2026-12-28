using System.IO.Compression;
using System.Text;
using stoves3.basInt.web.Services;
using Xunit;

namespace stoves3.basInt.tests
{
    public class IssueReportBuilderTests
    {
        [Theory]
        [InlineData("shot.png", "image/png", 1024, true, true)]
        [InlineData("anim.gif", "image/gif", 1024, true, true)]
        [InlineData("photo.jpeg", "image/jpeg", 10 * 1024 * 1024, true, true)]
        [InlineData("icon.svg", "image/svg+xml", 500, true, true)]
        [InlineData("scr.bmp", "image/bmp", 500, true, true)]
        [InlineData("scan.tiff", "image/tiff", 500, true, true)]
        [InlineData("huge.png", "image/png", 10 * 1024 * 1024 + 1, false, true)]
        [InlineData("bad.webp", "image/webp", 1024, false, true)]
        [InlineData("pack.zip", "application/zip", 25 * 1024 * 1024, true, false)]
        [InlineData("logs.tgz", "application/gzip", 2 * 1024 * 1024, true, false)]
        [InlineData("toobig.zip", "application/zip", 25 * 1024 * 1024 + 1, false, false)]
        public void ValidateAttachment_EnforcesGitHubLimits(string name, string mime, long size, bool expectValid, bool expectImage)
        {
            var res = IssueReportBuilder.ValidateAttachment(name, mime, size);
            Assert.Equal(expectValid, res.IsValid);
            Assert.Equal(expectImage, res.IsImage);
            if (!expectValid) Assert.False(string.IsNullOrWhiteSpace(res.ErrorMessage));
        }

        [Fact]
        public void BuildReport_PrioritizesUserContentAndEnforces64KbLimit()
        {
            string userDesc = "User repro steps: " + new string('A', 20000);
            var snap = new IssueDiagnosticsSnapshot
            {
                Sections = new List<IssueSectionItem>
                {
                    new() { Priority = 1, Label = "Browser", Heading = "Browser", MarkdownContent = "Chrome 131" },
                    new() { Priority = 2, Label = "Program", Heading = "Program", MarkdownContent = "TEST.BAS" },
                    new() { Priority = 10, Label = "BAS Code", Heading = "BAS Code", MarkdownContent = "```basic\n" + new string('X', 50000) + "\n```" },
                    new() { Priority = 16, Label = "Images", Heading = "Images", MarkdownContent = "Should be omitted" }
                }
            };

            var report = IssueReportBuilder.BuildReport(
                new IssueUserInput { IssueType = "Bug Report", Title = "Test truncation", Description = userDesc },
                snap);

            Assert.True(report.BodyUtf8Bytes <= IssueReportBuilder.MaxBodyBytes,
                $"Expected <= 65536 bytes, got {report.BodyUtf8Bytes}");
            Assert.Contains(userDesc, report.MarkdownBody);
            Assert.Contains("Chrome 131", report.MarkdownBody);
            Assert.Contains("TEST.BAS", report.MarkdownBody);
            Assert.Equal("Included", report.SummaryBullets.First(b => b.Label == "Browser").Status);
            Assert.Equal("Truncated", report.SummaryBullets.First(b => b.Label == "BAS Code").Status);
            Assert.Equal("Omitted", report.SummaryBullets.First(b => b.Label == "Images").Status);
            Assert.False(report.UserContentExceededLimit);
        }

        [Fact]
        public void SummarizeZipArchive_ComputesSha256AndListsEntries()
        {
            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var e1 = z.CreateEntry("SUB/GAME.BAS");
                    using (var s1 = e1.Open())
                    {
                        s1.Write(Encoding.ASCII.GetBytes("PRINT 1"));
                    }
                    var e2 = z.CreateEntry("DATA/LEVEL1.DAT");
                    using (var s2 = e2.Open())
                    {
                        s2.Write(new byte[128]);
                    }
                }
                zipBytes = ms.ToArray();
            }

            var summary = IssueReportBuilder.SummarizeZipArchive("MYGAME.ZIP", zipBytes);
            Assert.Equal("MYGAME.ZIP", summary.FileName);
            Assert.Equal(zipBytes.Length, summary.ByteLength);
            Assert.Equal(64, summary.Sha256Hex.Length);
            Assert.Contains(summary.Entries, e => e.StartsWith("SUB/GAME.BAS"));
            Assert.Contains(summary.Entries, e => e.StartsWith("DATA/LEVEL1.DAT"));
        }

        [Fact]
        public void BuildReport_CollectsAllExpectedSectionsFromSession()
        {
            var store = new ExportArchiveStore();
            using var session = new WebQBasicSession(store);
            session.LogError("Upload error: synthetic test failure");
            session.ShellCommandHistory.Add("HELP");
            session.ShellTranscript.Add("C:\\QBASIC> HELP");

            var browser = new BrowserDiagnostics
            {
                BrowserNameAndVersion = "Chrome 131",
                OperatingSystem = "Linux",
                IncognitoOrPrivate = "Likely Standard",
                BrowserProfile = "Not exposed by browser APIs",
                Viewport = "1440x900",
                ZoomLevel = "~100%"
            };

            var snap = IssueReportBuilder.CollectSnapshot(
                session, browser, "Top toast warning", "data:image/png;base64,iVBORw0KGgo=", includeCrtScreenshot: true);
            var report = IssueReportBuilder.BuildReport(
                new IssueUserInput { IssueType = "Bug Report", Title = "Full snapshot", Description = "Testing snapshot" },
                snap);

            Assert.True(report.BodyUtf8Bytes <= IssueReportBuilder.MaxBodyBytes);
            Assert.Contains("Chrome 131", report.MarkdownBody);
            Assert.Contains("Top toast warning", report.MarkdownBody);
            Assert.Contains("RAM:", report.MarkdownBody);
            Assert.Contains("VRAM:", report.MarkdownBody);
            Assert.Contains("synthetic test failure", report.MarkdownBody);
            Assert.Contains("MS-DOS Shell Session", report.MarkdownBody);
            Assert.Contains("Active Color Palette", report.MarkdownBody);
            Assert.True(report.IncludeCrtScreenshotInBundle);
        }

        [Fact]
        public void BuildPrefilledGitHubNewIssueUrl_IncludesLabelsParameter()
        {
            string urlWithLabel = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl("Suggestion title", "Body text", new[] { "enhancement" });
            Assert.Contains("&labels=enhancement", urlWithLabel);

            string urlMulti = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl("Bug", "Body", new[] { "bug", "help wanted" });
            Assert.Contains("&labels=bug%2Chelp%20wanted", urlMulti);

            string urlNoLabel = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl("Plain", "Body");
            Assert.DoesNotContain("&labels=", urlNoLabel);
        }

        [Fact]
        public void BuildPrefilledGitHubNewIssueUrl_PreservesBasSourceWhenLogsOverflowUrl()
        {
            string basSource = "SCREEN 13\nWINDOW SCREEN (-320, -200)-(320, 200)\nLINE (-20, -20)-(20, 20), 15\nEND";
            var snap = new IssueDiagnosticsSnapshot
            {
                OriginalBasFileName = "3DBOX.BAS",
                OriginalBasSource = basSource,
                Sections = new List<IssueSectionItem>
                {
                    new() { Priority = 1, Label = "Browser", Heading = "Browser Environment", MarkdownContent = "- **Browser:** Chrome" },
                    new() { Priority = 2, Label = "Program", Heading = "Active BAS Program", MarkdownContent = "- **Program:** `3DBOX.BAS`" },
                    new() { Priority = 7, Label = "Log", Heading = "Virtual PC Runtime Log", MarkdownContent = "```text\n" + string.Join("\n", Enumerable.Repeat("[22:39:55] [WARN] BLOAD notice: missing file on disk", 150)) + "\n```" },
                    new() { Priority = 10, Label = "BAS", Heading = "Original BAS Source (`3DBOX.BAS`)", MarkdownContent = "```basic\n" + basSource + "\n```" }
                }
            };

            var report = IssueReportBuilder.BuildReport(
                new IssueUserInput { IssueType = "Bug Report", Title = "WINDOW SCREEN missing", Description = "Cube draws at top-left." },
                snap);

            string url = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl(
                report.Title, report.MarkdownBody, report.Labels, report.UserMarkdownBlock, snap);

            Assert.True(url.Length <= 7250, $"Expected compact URL <= 7250 chars, got {url.Length}");
            Assert.Contains("&labels=bug", url);
            string bodyParam = Uri.UnescapeDataString(url.Substring(url.IndexOf("&body=", StringComparison.Ordinal) + 6));
            Assert.Contains("Cube draws at top-left.", bodyParam);
            Assert.Contains("WINDOW SCREEN (-320, -200)-(320, 200)", bodyParam);
            Assert.Contains("```basic", bodyParam);
            // Every ``` fence opened must be closed
            int fenceCount = 0, idx = 0;
            while ((idx = bodyParam.IndexOf("```", idx, StringComparison.Ordinal)) >= 0) { fenceCount++; idx += 3; }
            Assert.Equal(0, fenceCount % 2);
        }

        [Fact]
        public void BuildPrefilledGitHubNewIssueUrl_TruncatesHugeBasCleanlyWithClosedFence()
        {
            string hugeBas = string.Join("\n", Enumerable.Range(1, 400).Select(i => $"PRINT \"LINE {i:D3} OF HUGE BASIC PROGRAM\""));
            var snap = new IssueDiagnosticsSnapshot
            {
                OriginalBasFileName = "HUGE.BAS",
                OriginalBasSource = hugeBas,
                Sections = new List<IssueSectionItem>
                {
                    new() { Priority = 2, Label = "Program", Heading = "Active BAS Program", MarkdownContent = "- **Program:** `HUGE.BAS`" },
                    new() { Priority = 10, Label = "BAS", Heading = "Original BAS Source (`HUGE.BAS`)", MarkdownContent = "```basic\n" + hugeBas + "\n```" }
                }
            };
            var report = IssueReportBuilder.BuildReport(
                new IssueUserInput { IssueType = "Bug Report", Title = "Huge BAS", Description = "Check truncation." },
                snap);

            string url = IssueReportBuilder.BuildPrefilledGitHubNewIssueUrl(
                report.Title, report.MarkdownBody, report.Labels, report.UserMarkdownBlock, snap);

            Assert.True(url.Length <= 7250);
            string bodyParam = Uri.UnescapeDataString(url.Substring(url.IndexOf("&body=", StringComparison.Ordinal) + 6));
            Assert.Contains("#### Original BAS Source (`HUGE.BAS`)", bodyParam);
            Assert.Contains("PRINT \"LINE 001", bodyParam);
            Assert.Contains("truncated for URL limit", bodyParam);
            int fenceCount = 0, idx = 0;
            while ((idx = bodyParam.IndexOf("```", idx, StringComparison.Ordinal)) >= 0) { fenceCount++; idx += 3; }
            Assert.Equal(0, fenceCount % 2);

            byte[] zipBytes = IssueReportBuilder.BuildAttachmentsBundleZip(
                null, null, null, null, null, "HUGE.BAS", hugeBas, report.MarkdownBody);
            Assert.NotNull(zipBytes);
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("HUGE.BAS"));
            Assert.NotNull(zip.GetEntry("issue-report-full.md"));
        }
    }
}
