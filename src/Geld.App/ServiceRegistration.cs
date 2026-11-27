using Geld.App.Backup;
using Geld.App.Budgeting;
using Geld.App.Kindergeld;
using Geld.App.Sync;
using Geld.Domain.Storage;

namespace Geld.App;

/// <summary>The composition root: registers Shell and feature services (HttpClient is provided by host or tests).</summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddAppServices(this IServiceCollection services) => services
        .AddSingleton<IKeyValueStore, LocalStorage>()
        .AddSingleton<DataStore>()
        .AddSingleton<AppState>()
        .AddSingleton<Dialogs>()
        .AddSingleton<Browser>()
#pragma warning disable RS0030 // The composition root: the one place that picks the real clock (ADR 3).
        .AddSingleton(TimeProvider.System)
#pragma warning restore RS0030
        .AddSingleton<KindergeldService>()
        .AddSingleton<BudgetService>()
        .AddSingleton<BackupService>()
        .AddSingleton<AccountService>()
        .AddSingleton<SyncService>();
}
