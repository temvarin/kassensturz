using Geld.Domain.Budgeting;
using Geld.Domain.SharedKernel;

namespace Geld.Domain.Contracts;

// A budget's JSON, shared across localStorage, backups, sync responses, and Blob documents.

/// <param name="Day">
/// The day of the month. A cost every few weeks writes the day of its first date, so every reader stays compatible.
/// </param>
/// <param name="EveryWeeks">null for a cost every month. Added on 2026-11-04 (protocol 4).</param>
/// <param name="First">The first debit of a cost every few weeks.</param>
public sealed record DeductionJson(Guid Id, string Name, decimal Amount, int Day, int? EveryWeeks = null, DateOnly? First = null) : IItem
{
    public static DeductionJson From(Deduction d) => d.Schedule switch
    {
        MonthlyOn monthly => new(d.Id, d.Name, d.Amount, monthly.Day),
        EveryWeeks every => new(d.Id, d.Name, d.Amount, every.First.Day, every.Weeks, every.First),
        _ => throw new ArgumentOutOfRangeException(nameof(d), d.Schedule, "Unknown schedule."),
    };

    /// <exception cref="ArgumentException">A cost every few weeks has no first date.</exception>
    public Deduction ToDomain() => new(Id, Name, Amount, EveryWeeks is { } weeks
        ? new EveryWeeks(weeks, First ?? throw new ArgumentException("A cost every few weeks needs its first date.", nameof(First)))
        : new MonthlyOn(Day));
}

public sealed record BudgetJson
{
    public decimal NetSalary { get; init; }
    public IReadOnlyList<DeductionJson> Deductions { get; init; } = [];
    public IReadOnlyList<PlannedSpending> Planned { get; init; } = [];

    /// <summary>Added on 2026-10-25; older documents have none.</summary>
    public Reserve? Reserve { get; init; }

    public static BudgetJson From(IReadOnlyBudget budget) => new()
    {
        NetSalary = budget.NetSalary,
        Deductions = [.. budget.Deductions.Select(DeductionJson.From)],
        Planned = budget.Planned,
        Reserve = budget.Reserve,
    };

    /// <exception cref="ArgumentException">It breaks the budget's rules.</exception>
    public Budget ToDomain() => new(NetSalary, Deductions.Select(d => Json.Item(d).ToDomain()), Planned, Reserve);
}
