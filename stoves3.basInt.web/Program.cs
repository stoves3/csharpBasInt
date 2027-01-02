using Microsoft.AspNetCore.Http.Features;
using stoves3.basInt.web.Components;
using stoves3.basInt.web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(opts =>
    {
        opts.MaximumReceiveMessageSize = 2 * 1024 * 1024;
    });

builder.Services.Configure<FormOptions>(opts =>
{
    opts.MultipartBodyLengthLimit = 100L * 1024 * 1024;
});

builder.Services.AddSingleton<ExportArchiveStore>();
builder.Services.AddSingleton<PendingIssueContextStore>();
builder.Services.AddSingleton<GitHubIssueService>();
builder.Services.AddScoped<WebQBasicSession>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapGet("/api/export/{id}", (string id, ExportArchiveStore store) =>
{
    if (!store.TryGet(id, out var item))
    {
        return Results.NotFound("Export package expired or not found.");
    }
    return Results.File(item.Bytes, item.ContentType, item.FileName);
});

app.MapPost("/api/github-issue", async (
    HttpRequest request,
    PendingIssueContextStore contextStore,
    GitHubIssueService issueService,
    CancellationToken ct) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { message = "Expected multipart/form-data payload." });
    }

    var form = await request.ReadFormAsync(ct);
    string contextId = form["contextId"].ToString();
    string issueType = form["issueType"].ToString();
    string title = form["title"].ToString();
    string description = form["description"].ToString();
    bool includeCrt = !string.Equals(form["includeCrtScreenshot"].ToString(), "false", StringComparison.OrdinalIgnoreCase);
    string clipboardFlagsRaw = form["clipboardFlags"].ToString();
    var clipboardFlags = new HashSet<int>();
    if (!string.IsNullOrWhiteSpace(clipboardFlagsRaw))
    {
        foreach (var part in clipboardFlagsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out int idx)) clipboardFlags.Add(idx);
        }
    }

    if (!contextStore.TryGet(contextId, out var ctx))
    {
        return Results.BadRequest(new { message = "Diagnostic session expired. Please close and reopen the issue reporter to refresh." });
    }

    var snapshot = ctx.Snapshot;
    if (!includeCrt && snapshot != null)
    {
        snapshot = new IssueDiagnosticsSnapshot
        {
            CapturedUtc = snapshot.CapturedUtc,
            Browser = snapshot.Browser,
            Sections = snapshot.Sections,
            CrtScreenshotDataUrl = null,
            CrtScreenshotMimeType = null,
            CrtScreenshotBytes = null,
            HasSourceZip = snapshot.HasSourceZip,
            SourceZipFileName = snapshot.SourceZipFileName,
            SourceZipByteLength = snapshot.SourceZipByteLength,
            AttachSourceZipBytes = snapshot.AttachSourceZipBytes,
            SourceZipSummary = snapshot.SourceZipSummary,
            OriginalBasFileName = snapshot.OriginalBasFileName,
            OriginalBasSource = snapshot.OriginalBasSource
        };
    }

    var userFiles = new List<(string FileName, string ContentType, byte[] Bytes, bool IsClipboard)>();
    for (int i = 0; i < form.Files.Count; i++)
    {
        var f = form.Files[i];
        var validation = IssueReportBuilder.ValidateAttachment(f.FileName, f.ContentType, f.Length);
        if (!validation.IsValid)
        {
            ctx.LogErrorCallback?.Invoke($"Issue attachment rejected: {validation.ErrorMessage}");
            return Results.BadRequest(new { message = validation.ErrorMessage });
        }
        using var ms = new MemoryStream();
        await f.CopyToAsync(ms, ct);
        userFiles.Add((f.FileName, f.ContentType, ms.ToArray(), clipboardFlags.Contains(i)));
    }

    var userInput = new IssueUserInput
    {
        IssueType = string.IsNullOrWhiteSpace(issueType) ? "Bug Report" : issueType,
        Title = title,
        Description = description
    };

    var result = await issueService.SubmitAsync(userInput, snapshot, ctx.SourceZipBytes, userFiles, ct);
    if (!result.SubmittedOnline && !result.IsNotConfigured)
    {
        ctx.LogErrorCallback?.Invoke($"GitHub issue direct submission unavailable: {result.Message}");
    }
    return Results.Ok(result);
}).DisableAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

if (OperatingSystem.IsWindows())
{
    try { WinMmTimer.timeBeginPeriod(1); } catch { }
    app.Lifetime.ApplicationStopping.Register(() =>
    {
        try { WinMmTimer.timeEndPeriod(1); } catch { }
    });
}

app.Run();

internal static class WinMmTimer
{
    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    internal static extern uint timeBeginPeriod(uint uPeriod);

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    internal static extern uint timeEndPeriod(uint uPeriod);
}
