using Geld.Server.Sync;

namespace Geld.Server.Tests;

/// <summary>
/// The documents in memory instead of in Azure Blob Storage: used by the server's and the app's tests.
/// Passes the same contract tests as the real store (DocumentStoreContract), so it can't drift from it.
/// </summary>
public sealed class MemoryDocumentStore : IDocumentStore
{
    private readonly Dictionary<string, StoredDocument> stored = [];
    private readonly Lock gate = new();

    public IEnumerable<string> Ids
    {
        get
        {
            lock (gate) return [.. stored.Keys.Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>How often each document was saved.</summary>
    public Dictionary<string, int> Saves { get; } = [];

    /// <summary>Another phone's save, just after this request read the document.</summary>
    public Func<Task>? BeforeNextSave { get; set; }

    public Task<StoredDocument?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        lock (gate) return Task.FromResult(stored.GetValueOrDefault(id));
    }

    public async Task<bool> TrySaveAsync(string id, string json, string? expectedETag, CancellationToken cancellationToken = default)
    {
        if (BeforeNextSave is { } other)
        {
            BeforeNextSave = null;
            await other();
        }
        lock (gate)
        {
            var current = stored.GetValueOrDefault(id);
            if (current?.ETag != expectedETag) return false;
            var nextTag = ((current is null ? 0 : int.Parse(current.ETag, System.Globalization.CultureInfo.InvariantCulture)) + 1)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            stored[id] = new StoredDocument(json, nextTag);
            Saves[id] = Saves.GetValueOrDefault(id) + 1;
            return true;
        }
    }
}
