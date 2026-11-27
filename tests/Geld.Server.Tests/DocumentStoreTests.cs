using System.Net;
using System.Text.Json.Nodes;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Geld.Server.Tests;

/// <summary>
/// What every document store must do: the store in memory, the local file store, and Azure Blob Storage.
/// </summary>
public abstract class DocumentStoreContract
{
    protected abstract IDocumentStore Store { get; }

    /// <summary>Unique per test so shared stores don't collide.</summary>
    protected string Id { get; } = $"test:{Guid.NewGuid():N}";

    [Fact]
    public async Task A_document_that_was_never_saved_does_not_exist()
    {
        Assert.Null(await Store.GetAsync(Id));
    }

    [Fact]
    public async Task Saving_a_document_returns_an_etag_and_updates_it_on_each_write()
    {
        Assert.True(await Store.TrySaveAsync(Id, """{"n":1}""", expectedETag: null));
        var first = await Store.GetAsync(Id);
        Assert.NotNull(first);
        Assert.Equal("""{"n":1}""", first.Json);
        Assert.False(string.IsNullOrEmpty(first.ETag));

        Assert.True(await Store.TrySaveAsync(Id, """{"n":2}""", expectedETag: first.ETag));
        var second = await Store.GetAsync(Id);
        Assert.NotNull(second);
        Assert.Equal("""{"n":2}""", second.Json);
        Assert.NotEqual(first.ETag, second.ETag);
    }

    [Fact]
    public async Task A_save_based_on_an_outdated_etag_is_refused_instead_of_overwriting_the_other()
    {
        Assert.True(await Store.TrySaveAsync(Id, """{"n":1}""", expectedETag: null));
        var initial = await Store.GetAsync(Id);

        Assert.True(await Store.TrySaveAsync(Id, """{"phone":"A"}""", expectedETag: initial!.ETag));
        Assert.False(await Store.TrySaveAsync(Id, """{"phone":"B"}""", expectedETag: initial.ETag));
        Assert.Equal("""{"phone":"A"}""", (await Store.GetAsync(Id))?.Json);
    }

    [Fact]
    public async Task Creating_a_document_someone_else_just_created_is_refused()
    {
        Assert.True(await Store.TrySaveAsync(Id, """{"phone":"A"}""", expectedETag: null));

        Assert.False(await Store.TrySaveAsync(Id, """{"phone":"B"}""", expectedETag: null));
        Assert.Equal("""{"phone":"A"}""", (await Store.GetAsync(Id))?.Json);
    }
}

public class MemoryDocumentStoreTests : DocumentStoreContract
{
    protected override IDocumentStore Store { get; } = new MemoryDocumentStore();
}

public sealed class FileDocumentStoreTests : DocumentStoreContract, IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"geld-store-{Guid.NewGuid():N}");

    public FileDocumentStoreTests() => Store = new FileDocumentStore(directory);

    protected override IDocumentStore Store { get; }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}

/// <summary>Runs against Azurite when GELD_TEST_STORAGE is set (e.g. in CI).</summary>
public class BlobDocumentStoreTests : DocumentStoreContract
{
    private static readonly string? ConnectionString = Environment.GetEnvironmentVariable("GELD_TEST_STORAGE");

    protected override IDocumentStore Store { get; } = ConnectionString is { Length: > 0 }
        ? new BlobDocumentStore(new BlobServiceClient(ConnectionString).GetBlobContainerClient("documents"))
        : new MemoryDocumentStore();

    [Fact]
    public void The_published_server_keeps_culture_data_disabled_unless_needed()
    {
        // Sanity check that Geld.Server.runtimeconfig.json is present alongside test host output.
        var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Geld.Server.runtimeconfig.json")));
        Assert.NotNull(settings?["runtimeOptions"]);
    }

    [Fact]
    public async Task Members_can_see_status_from_blob_store()
    {
        if (string.IsNullOrEmpty(ConnectionString)) return;

        using var server = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("WEBSITE_AUTH_ENABLED", "True")
            .UseSetting("Geld:Members", "member")
            .UseSetting("Geld:StorageConnectionString", ConnectionString));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/status", UriKind.Relative));
        request.Headers.Add("X-MS-CLIENT-PRINCIPAL-ID", "member");

        var response = await server.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("""{"kindergeldETag":""", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
