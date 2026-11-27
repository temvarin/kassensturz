using Geld.Domain.Budgeting;
using Geld.Domain.Sync;

namespace Geld.Domain.Contracts;

// The JSON of POST /api/sync, and of the sync state a phone keeps in localStorage.
// The IsEmpty properties are kept on wire contracts so stored/sent shapes stay stable.

/// <param name="Settings">null if unchanged; last and optional so protocol 2 requests still reach the protocol check.</param>
public sealed record BudgetChangesJson(
    ItemChanges<DeductionJson> Deductions, ItemChanges<PlannedSpending> Planned, BudgetSettings? Settings = null)
{
    public bool IsEmpty => Settings is null && Deductions.IsEmpty && Planned.IsEmpty;

    public static BudgetChangesJson From(BudgetChanges changes) => new(
        new([.. changes.Deductions.Changed.Select(DeductionJson.From)], changes.Deductions.Removed),
        changes.Planned,
        changes.Settings);

    public BudgetChanges ToDomain()
    {
        Json.NoNulls(Deductions);
        Json.NoNulls(Planned);
        return new(Settings, new([.. Deductions.Changed.Select(d => d.ToDomain())], Deductions.Removed), Planned);
    }
}

/// <summary>The body of <c>POST /api/sync</c>, and the unanswered changes a phone keeps.</summary>
/// <param name="Protocol">
/// Increments when an item or settings shape changes incompatibly; protocol 4 added repeating every-few-weeks costs.
/// </param>
/// <param name="UserId">Optional only so that requests of older apps, which have none, still reach the protocol check.</param>
public sealed record SyncRequestJson(int Protocol, KindergeldChanges Kindergeld, BudgetChangesJson Budget, string? UserId = null)
{
    public const int CurrentProtocol = 4;

    public bool IsEmpty => Kindergeld.IsEmpty && Budget.IsEmpty;

    public static SyncRequestJson From(SyncRequest request) =>
        new(CurrentProtocol, request.Kindergeld, BudgetChangesJson.From(request.Budget), request.UserId);

    /// <exception cref="ArgumentException">It names no account, or an item is missing.</exception>
    public SyncRequest ToDomain()
    {
        Json.NoNulls(Kindergeld.Entries);
        return new(Kindergeld, Budget.ToDomain(),
            UserId ?? throw new ArgumentException("The request names no account.", nameof(UserId)));
    }
}

/// <summary>The answer to <c>POST /api/sync</c>.</summary>
public sealed record SyncResponseJson(KindergeldJson Kindergeld, BudgetJson Budget)
{
    public static SyncResponseJson From(SyncResponse response) =>
        new(KindergeldJson.From(response.Kindergeld), BudgetJson.From(response.Budget));

    /// <exception cref="ArgumentException">It breaks the domain's rules.</exception>
    public SyncResponse ToDomain() => new(Kindergeld.ToDomain(), Budget.ToDomain());
}

public sealed record SyncStateJson(string UserId, DateTimeOffset LastSync, KindergeldJson Kindergeld, BudgetJson Budget)
{
    public static SyncStateJson From(SyncState state) =>
        new(state.UserId, state.LastSync, KindergeldJson.From(state.Kindergeld), BudgetJson.From(state.Budget));

    public SyncState ToDomain() => new(UserId, LastSync, Kindergeld.ToDomain(), Budget.ToDomain());
}
