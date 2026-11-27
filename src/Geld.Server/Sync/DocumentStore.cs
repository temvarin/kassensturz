using System.Security.Cryptography;
using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Geld.Server.Sync;

public sealed record StoredDocument(string Json, string ETag);

/// <summary>
/// The synced documents: <c>kindergeld</c>, shared by the family, and <c>budget:{user id}</c>, one per member.
/// Small JSON documents read and written whole with ETag compare-and-set concurrency.
/// </summary>
public interface IDocumentStore
{
    Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves only if the document matches <paramref name="expectedETag"/> (null for a new document), so concurrent saves
    /// cannot overwrite each other unnoticed.
    /// </summary>
    Task<bool> TrySaveAsync(string id, string json, string? expectedETag, CancellationToken cancellationToken = default);
}

/// <summary>The documents in Azure Blob Storage (<c>documents</c> container with Blob Versioning for 180-day undo).</summary>
public sealed class BlobDocumentStore(BlobContainerClient container) : IDocumentStore
{
    private static readonly BlobHttpHeaders JsonHeaders = new() { ContentType = "application/json; charset=utf-8" };

    public async Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await Blob(id).DownloadContentAsync(cancellationToken);
            return new StoredDocument(result.Value.Content.ToString(), result.Value.Details.ETag.ToString());
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
    }

    public async Task<bool> TrySaveAsync(string id, string json, string? expectedETag, CancellationToken cancellationToken = default)
    {
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var options = new BlobUploadOptions
        {
            HttpHeaders = JsonHeaders,
            Conditions = expectedETag is null
                ? new BlobRequestConditions { IfNoneMatch = ETag.All }
                : new BlobRequestConditions { IfMatch = new ETag(expectedETag) },
        };
        try
        {
            await Blob(id).UploadAsync(BinaryData.FromString(json), options, cancellationToken);
            return true;
        }
        catch (RequestFailedException e) when (e.Status is 409 or 412)
        {
            return false;
        }
    }

    private BlobClient Blob(string id) => container.GetBlobClient($"{id.Replace(':', '/')}.json");
}

/// <summary>Local file-backed document store for Development without Azurite.</summary>
public sealed class FileDocumentStore(string directory) : IDocumentStore
{
    private readonly Lock gate = new();

    public Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            var path = FilePath(id);
            if (!File.Exists(path)) return Task.FromResult<StoredDocument?>(null);
            var json = File.ReadAllText(path, Encoding.UTF8);
            return Task.FromResult<StoredDocument?>(new StoredDocument(json, ComputeETag(json)));
        }
    }

    public Task<bool> TrySaveAsync(string id, string json, string? expectedETag, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            var path = FilePath(id);
            var exists = File.Exists(path);
            if (expectedETag is null && exists) return Task.FromResult(false);
            if (expectedETag is not null && (!exists || ComputeETag(File.ReadAllText(path, Encoding.UTF8)) != expectedETag))
                return Task.FromResult(false);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temp, json, Encoding.UTF8);
            File.Move(temp, path, overwrite: true);
            return Task.FromResult(true);
        }
    }

    private string FilePath(string id) => Path.Combine(directory, $"{id.Replace(':', Path.DirectorySeparatorChar)}.json");

    private static string ComputeETag(string json) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
}
