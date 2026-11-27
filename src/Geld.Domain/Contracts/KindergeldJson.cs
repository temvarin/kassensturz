using Geld.Domain.Kindergeld;

namespace Geld.Domain.Contracts;

// The pot's JSON, shared across localStorage, backups, sync responses, and Blob documents.
public sealed record KindergeldJson
{
    public int Children { get; init; } = 1;
    public int? EndDigit { get; init; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Entry> Entries { get; init; } = [];

    public static KindergeldJson From(IReadOnlyKindergeldPot pot) =>
        new() { Children = pot.Children, EndDigit = pot.EndDigit, Entries = pot.Entries };

    /// <exception cref="ArgumentException">It breaks the pot's rules.</exception>
    public KindergeldPot ToDomain() => new(Children, EndDigit, Entries);
}
