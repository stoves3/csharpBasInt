using stoves3.basInt.web.Components;
using stoves3.basInt.web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(opts =>
    {
        opts.MaximumReceiveMessageSize = 2 * 1024 * 1024;
    });

builder.Services.AddSingleton<ExportArchiveStore>();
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
    return Results.File(item.ZipBytes, "application/zip", item.FileName);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
