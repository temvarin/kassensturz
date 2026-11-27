using Azure.Identity;
using Azure.Storage.Blobs;
using Geld.Server.Account;
using Geld.Server.Hosting;
using Geld.Server.Sync;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddFamilySignIn();
#pragma warning disable RS0030 // The composition root: the one place that picks the real clock (ADR 3).
builder.Services.AddSingleton(TimeProvider.System);
#pragma warning restore RS0030
builder.Services.AddSingleton<IDocumentStore>(services =>
{
    var config = services.GetRequiredService<IConfiguration>();
    if (config["Geld:StorageUri"] is { Length: > 0 } uri)
        return new BlobDocumentStore(new BlobServiceClient(new Uri(uri), new DefaultAzureCredential()).GetBlobContainerClient("documents"));
    if (config["Geld:StorageConnectionString"] is { Length: > 0 } cs)
        return new BlobDocumentStore(new BlobServiceClient(cs).GetBlobContainerClient("documents"));
    if (builder.Environment.IsDevelopment())
        return new FileDocumentStore(Path.Combine(builder.Environment.ContentRootPath, ".dev-data"));
    throw new InvalidOperationException("The configuration value Geld:StorageUri is missing.");
});
var app = builder.Build();

app.UseSecurityHeaders();
// After the security headers, so that 401 and 403 answers carry them too.
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapWhoAmI();
// Everything else under /api is for members only. Easy Auth lets everyone through,
// because the app must load without a sign-in, so this is the gate.
var api = app.MapGroup("/api").RequireAuthorization(Members.Policy);
api.MapGet("/status", async (IDocumentStore documents, CancellationToken cancellationToken) =>
    new { KindergeldETag = (await documents.GetAsync("kindergeld", cancellationToken))?.ETag });
api.MapPost("/sync", SyncEndpoint.Handle);
api.Map("{**path}", () => Results.NotFound());

// Routes like /budget exist only inside the app. index.html is never cached so new releases are picked up.
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
});

app.Run();

/// <summary>Entry point; public for the tests' <c>WebApplicationFactory</c>.</summary>
public partial class Program;
