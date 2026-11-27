using System.Text.Json;
using System.Text.Json.Nodes;

namespace Geld.Domain.Tests;

public class DataStoreTests
{
    private static readonly DateOnly Today = new(2026, 10, 14);

    /// <summary>In-memory stand-in for localStorage.</summary>
    private sealed class MemoryStore(Dictionary<string, string>? initial = null) : IKeyValueStore
    {
        public Dictionary<string, string> Data { get; } = initial ?? [];
        public string? Read(string key) => Data.GetValueOrDefault(key);
        public void Write(string key, string value) => Data[key] = value;
        public void Remove(string key) => Data.Remove(key);
    }

    [Fact]
    public void Starts_empty()
    {
        var data = new DataStore(new MemoryStore()).Load();

        Assert.True(data.IsEmpty);
        Assert.Null(data.LastBackup);
    }

    [Fact]
    public void Saved_data_loads_back_unchanged()
    {
        var memory = new MemoryStore();
        var data = new AppData();
        data.Kindergeld.Configure(children: 2, endDigit: 4);
        var payment = data.Kindergeld.Receive(Today, 518, "Oktober");
        var jacket = data.Kindergeld.Spend(Today, 49.99m, "Kleidung", "Winterjacke");
        data.Budget.SetSalary(2850);
        var rent = data.Budget.AddDeduction("Miete", 1150, new MonthlyOn(1));
        var mealPlan = data.Budget.AddDeduction("Kita-Essen", 62, new EveryWeeks(4, new(2026, 10, 5)));
        var makeUp = data.Budget.Plan(2026, 10, "Make-up", 45);
        data.Budget.SetReserve(2300, Today);
        data.MarkBackedUp(Today);
        new DataStore(memory).Save(data);

        var loaded = new DataStore(memory).Load();

        Assert.Equal((2, 4), (loaded.Kindergeld.Children, loaded.Kindergeld.EndDigit));
        Assert.Equal([jacket, payment], loaded.Kindergeld.Entries);
        Assert.Equal(2850m, loaded.Budget.NetSalary);
        Assert.Equal([rent, mealPlan], loaded.Budget.Deductions);
        Assert.Equal([makeUp], loaded.Budget.Planned);
        Assert.Equal(new Reserve(2300, Today), loaded.Budget.Reserve);
        Assert.Equal(Today, loaded.LastBackup);
    }

    [Fact]
    public void A_backup_file_reads_back_as_the_same_data()
    {
        var data = new AppData();
        data.Kindergeld.Receive(Today, 518);

        var restored = DataStore.TryRead(DataStore.Serialize(data));

        Assert.Equal(data.Kindergeld.Entries, restored?.Kindergeld.Entries);
    }

    [Fact]
    public void Data_restored_from_a_backup_counts_as_backed_up_on_the_day_of_the_file()
    {
        var data = new AppData();
        data.Kindergeld.Receive(Today, 518);

        var file = DataStore.Backup(data, Today);

        Assert.Null(data.LastBackup); // not until the file is actually saved
        Assert.Equal(Today, DataStore.TryRead(file)?.LastBackup);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"some":"other file"}""")]
    [InlineData("""{"schema":4,"data":{}}""")] // from a newer version of the app
    [InlineData("null")]
    public void A_file_that_is_not_a_backup_of_this_version_is_rejected(string json) =>
        Assert.Null(DataStore.TryRead(json));

    [Theory]
    [InlineData("""{"schema":1,"data":{"kindergeld":null,"budget":null}}""")]
    [InlineData("""{"schema":1,"data":{"kindergeld":{"children":0},"budget":{}}}""")]
    [InlineData("""{"schema":1,"data":{"kindergeld":{},"budget":{"netSalary":-100}}}""")]
    [InlineData("""{"schema":1,"data":{"kindergeld":{},"budget":{"reserve":{"amount":-1,"asOf":"2026-10-24"}}}}""")]
    [InlineData("""{"schema":1,"data":{"kindergeld":{"entries":[null]},"budget":{}}}""")]
    [InlineData("""{"schema":1,"data":{"kindergeld":{"entries":[{"id":"8c3f0b4e-1d2a-4c5b-9e6f-7a8b9c0d1e2f","kind":"Payment","date":"2026-10-14","amount":-518}]},"budget":{}}}""")]
    public void A_file_that_breaks_the_app_s_rules_is_rejected(string json) =>
        Assert.Null(DataStore.TryRead(json));

    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"schema":4,"data":{"kindergeld":{},"budget":{}}}""")] // after a rollback to an older version
    [InlineData("""{"schema":1,"data":{"kindergeld":{"children":0},"budget":{}}}""")]
    public void Unreadable_stored_data_is_kept_aside_and_the_app_starts_fresh(string stored)
    {
        var memory = new MemoryStore(new() { ["geld.data"] = stored });
        var store = new DataStore(memory);

        var data = store.Load();
        data.Kindergeld.Receive(Today, 518);
        store.Save(data);

        Assert.Equal(stored, store.Unreadable);
        Assert.Equal(518m, store.Load().Kindergeld.Received);
    }

    [Fact]
    public void Readable_or_missing_data_keeps_nothing_aside()
    {
        var memory = new MemoryStore();
        var store = new DataStore(memory);
        store.Load();
        store.Save(new AppData());
        store.Load();

        Assert.Null(store.Unreadable);
    }

    [Fact]
    public void Data_kept_aside_is_not_replaced_by_later_unreadable_data()
    {
        var memory = new MemoryStore(new() { ["geld.data"] = "{the original" });
        var store = new DataStore(memory);
        store.Load();
        memory.Data["geld.data"] = "{damaged again";

        store.Load();

        Assert.Equal("{the original", store.Unreadable);
    }

    [Fact]
    public void Data_kept_aside_can_be_discarded()
    {
        var store = new DataStore(new MemoryStore(new() { ["geld.data"] = "{not json" }));
        store.Load();

        store.DiscardUnreadable();

        Assert.Null(store.Unreadable);
    }

    [Fact]
    public void A_backup_is_due_as_soon_as_there_is_data_and_again_after_30_days()
    {
        var data = new AppData();
        Assert.False(data.NeedsBackup(Today)); // nothing to lose

        data.Kindergeld.Receive(Today, 518);
        Assert.True(data.NeedsBackup(Today));

        data.MarkBackedUp(Today);
        Assert.False(data.NeedsBackup(Today.AddDays(29)));
        Assert.True(data.NeedsBackup(Today.AddDays(30)));
    }

    [Fact]
    public void Schema_1_unanswered_settings_migrate_and_continue_syncing()
    {
        // Schema 1 (2026-10-25) kept unanswered budget salary/reserve fields directly inside unconfirmed.budget.
        const string schema1 = """
            {
              "schema": 1,
              "data": {
                "kindergeld": {
                  "children": 2,
                  "endDigit": 4,
                  "entries": [
                    { "id": "0e1f3d6c-6f9e-4d6d-b6b4-01b7e4501e84", "kind": "Payment", "date": "2026-10-12", "amount": 518 }
                  ]
                },
                "budget": {
                  "netSalary": 2850,
                  "deductions": [
                    { "id": "b7a329b6-836c-49c9-9d26-54f7ce962e39", "name": "Miete", "amount": 1150, "day": 1 }
                  ],
                  "planned": [],
                  "reserve": { "amount": 2300, "asOf": "2026-10-24" }
                },
                "lastBackup": "2026-10-15",
                "sync": {
                  "userId": "8a1c0e52",
                  "lastSync": "2026-10-25T07:45:00+00:00",
                  "kindergeld": { "children": 2, "endDigit": 4, "entries": [] },
                  "budget": { "netSalary": 2850, "deductions": [], "planned": [], "reserve": { "amount": 2300, "asOf": "2026-10-24" } }
                },
                "unconfirmed": {
                  "protocol": 2,
                  "kindergeld": { "entries": { "changed": [], "removed": [] } },
                  "budget": {
                    "deductions": { "changed": [], "removed": [] },
                    "planned": { "changed": [], "removed": [] },
                    "reserve": { "value": { "amount": 2150, "asOf": "2026-10-25" } }
                  },
                  "userId": "8a1c0e52"
                }
              }
            }
            """;

        var data = DataStore.TryRead(schema1)!;

        Assert.NotNull(data);
        var settings = data.Synced.StartSync("8a1c0e52").Request.Budget.Settings;
        Assert.Equal(new BudgetSettings(2850, new Reserve(2300, new DateOnly(2026, 10, 24))), settings);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Legacy_backup_schemas_load_without_losing_data(int schema)
    {
        var json = $$"""
            {
              "schema": {{schema}},
              "data": {
                "kindergeld": {
                  "children": 2,
                  "endDigit": 4,
                  "entries": [
                    { "id": "0e1f3d6c-6f9e-4d6d-b6b4-01b7e4501e84", "kind": "Payment", "date": "2026-10-12", "amount": 518 }
                  ]
                },
                "budget": {
                  "netSalary": 2850,
                  "deductions": [
                    { "id": "b7a329b6-836c-49c9-9d26-54f7ce962e39", "name": "Miete", "amount": 1150, "day": 1 }
                  ],
                  "planned": [
                    { "id": "b12cadf9-9224-41b8-be7e-6697c30730e9", "year": 2026, "month": 10, "name": "Make-up", "amount": 45 }
                  ]
                },
                "lastBackup": "2026-10-15"
              }
            }
            """;

        var loaded = DataStore.TryRead(json);

        Assert.NotNull(loaded);
        Assert.Equal(518m, loaded.Kindergeld.Received);
        Assert.Equal(2850m, loaded.Budget.NetSalary);
        Assert.Single(loaded.Budget.Deductions);
        Assert.Single(loaded.Budget.Planned);
        Assert.Equal(new DateOnly(2026, 10, 15), loaded.LastBackup);
    }

    [Fact]
    public void Legacy_stored_documents_without_reserve_or_weekly_schedule_deserialize_cleanly()
    {
        const string potV1 = """
            {"children":2,"endDigit":4,"entries":[{"id":"0e1f3d6c-6f9e-4d6d-b6b4-01b7e4501e84","kind":"Payment","date":"2026-10-12","amount":518,"category":null,"note":null}]}
            """;
        const string budgetV1 = """
            {"netSalary":2850,"deductions":[{"id":"b7a329b6-836c-49c9-9d26-54f7ce962e39","name":"Miete","amount":1150,"day":1}],"planned":[]}
            """;

        var pot = JsonSerializer.Deserialize(potV1, ApiJson.Default.KindergeldJson)!.ToDomain();
        var budget = JsonSerializer.Deserialize(budgetV1, ApiJson.Default.BudgetJson)!.ToDomain();

        Assert.Equal((2, 4, 518m), (pot.Children, pot.EndDigit, pot.Received));
        Assert.Equal(new MonthlyOn(1), Assert.Single(budget.Deductions).Schedule);
        Assert.Null(budget.Reserve);
    }

    [Fact]
    public void Older_protocol_sync_requests_reach_the_protocol_version_check()
    {
        const string protocol2 = """
            {
              "protocol": 2,
              "kindergeld": { "settings": null, "entries": { "changed": [], "removed": [] } },
              "budget": { "deductions": { "changed": [], "removed": [] }, "planned": { "changed": [], "removed": [] } }
            }
            """;

        var parsed = JsonSerializer.Deserialize(protocol2, ApiJson.Default.SyncRequestJson);

        Assert.NotNull(parsed);
        Assert.Equal(2, parsed.Protocol);
    }

    [Fact]
    public void Stored_data_and_api_json_keep_expected_wire_shapes()
    {
        var data = new AppData();
        data.Kindergeld.Receive(Today, 518);
        data.Budget.SetSalary(2850);
        data.Budget.AddDeduction("Kita-Essen", 62, new EveryWeeks(4, new(2026, 10, 5)));

        var local = JsonNode.Parse(DataStore.Serialize(data))!.AsObject();
        var backup = JsonNode.Parse(DataStore.Backup(data, Today))!.AsObject();
        var syncReq = JsonNode.Parse(JsonSerializer.Serialize(
            SyncRequestJson.From(data.Synced.StartSync("anna").Request), ApiJson.Default.SyncRequestJson))!.AsObject();

        Assert.Equal(DataStore.LocalSchema, local["schema"]!.GetValue<int>());
        Assert.Equal(DataStore.BackupSchema, backup["schema"]!.GetValue<int>());
        Assert.False(local["data"]!["kindergeld"]!["entries"]![0]!.AsObject().ContainsKey("note")); // DataJson omits nulls
        Assert.Equal(SyncRequestJson.CurrentProtocol, syncReq["protocol"]!.GetValue<int>());
        Assert.True(syncReq["kindergeld"]!.AsObject().ContainsKey("settings")); // ApiJson writes nulls
    }

    public static TheoryData<string, Action<AppData>> SingleThings => new()
    {
        { "an entry", data => data.Kindergeld.Receive(Today, 518) },
        { "the children", data => data.Kindergeld.Configure(2, null) },
        { "the Endziffer", data => data.Kindergeld.Configure(1, 4) },
        { "the salary", data => data.Budget.SetSalary(2500) },
        { "a fixed cost", data => data.Budget.AddDeduction("Miete", 900, new MonthlyOn(1)) },
        { "a planned spending", data => data.Budget.Plan(2026, 10, "Make-up", 30) },
        { "the Rücklage", data => data.Budget.SetReserve(1000, Today) },
    };

    [Theory, MemberData(nameof(SingleThings))]
    public void Anything_the_user_entered_counts_as_data_to_lose(string thing, Action<AppData> enter)
    {
        var data = new AppData();
        enter(data);

        Assert.False(data.IsEmpty, $"Only {thing} entered, yet the data counts as empty.");
        Assert.True(data.NeedsBackup(Today));
    }
}
