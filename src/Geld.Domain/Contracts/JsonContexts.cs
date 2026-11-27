using System.Text.Json;
using System.Text.Json.Serialization;
using Geld.Domain.SharedKernel;
using Geld.Domain.Sync;

namespace Geld.Domain.Contracts;

// Source-generated serializer contexts for trimming-safe WASM and server execution.

/// <summary>
/// The API and stored document JSON. Writes nulls and refuses missing or null non-nullable constructor parameters.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web,
    UseStringEnumConverter = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(WhoAmI))]
[JsonSerializable(typeof(SyncRequestJson))]
[JsonSerializable(typeof(SyncResponseJson))]
[JsonSerializable(typeof(KindergeldJson))]
[JsonSerializable(typeof(BudgetJson))]
public sealed partial class ApiJson : JsonSerializerContext;

/// <summary>The data on a phone and in backup files. Omits nulls.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(StoredJson))]
internal sealed partial class DataJson : JsonSerializerContext;

internal static class Json
{
    /// <summary>JSON can give a list item as null even though the type doesn't allow it.</summary>
    public static T Item<T>(T? item) where T : class =>
        item ?? throw new ArgumentException("An item of a list is missing (null).");

    public static void NoNulls<T>(ItemChanges<T> changes) where T : IItem
    {
        if (changes.Changed.Any(item => item is null))
            throw new ArgumentException("A changed item is missing (null).");
    }
}
