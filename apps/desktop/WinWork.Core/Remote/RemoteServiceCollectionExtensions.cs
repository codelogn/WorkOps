using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;
using WinWork.Core.Services;
using WinWork.Data.Repositories;

namespace WinWork.Core;

/// <summary>
/// Extension methods for registering remote API-backed services.
/// Call this INSTEAD of AddWinWorkDatabase() when in Remote storage mode.
/// AddWinWorkCore() is still called — services that use repository interfaces
/// (LinkService, TagService, etc.) will automatically use the remote repositories.
/// Services that inject WinWorkDbContext directly are re-registered to use remote implementations.
/// </summary>
public static class RemoteServiceCollectionExtensions
{
    /// <summary>
    /// Register remote API client and remote repository/service implementations.
    /// </summary>
    public static IServiceCollection AddWinWorkRemote(this IServiceCollection services, StorageConfigData config)
    {
        // ─── Storage configuration (singleton, shared) ──────────────
        services.AddSingleton<IStorageConfiguration, StorageConfiguration>();

        // ─── HTTP client ────────────────────────────────────────────
        services.AddSingleton<IRemoteApiClient>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<WinWorkApiClient>>();
            var httpClient = config.UsePeerSync
                ? new HttpClient(WinWork.Core.PeerSync.PeerCertificatePin.CreateHandler(config.PeerFingerprint ?? "")) { Timeout = TimeSpan.FromSeconds(30) }
                : new HttpClient();
            var client = new WinWorkApiClient(httpClient, logger);
            if (!string.IsNullOrEmpty(config.ApiBaseUrl))
                client.SetBaseUrl(config.ApiBaseUrl);
            if (config.UsePeerSync)
                client.SetApiKeyProvider(() => sp.GetRequiredService<ISecretStorage>().RetrieveAsync(WinWork.Core.PeerSync.PeerSyncManager.CredentialKey(config.PeerInstanceId ?? "")));
            return client;
        });

        // ─── Remote repository implementations ─────────────────────
        // These replace the SQLite repositories from AddWinWorkDatabase().
        // Services like LinkService, TagService, SettingsService that inject
        // IxxxRepository will automatically use these remote implementations.
        services.AddScoped<ILinkRepository, RemoteLinkRepository>();
        services.AddScoped<ITagRepository, RemoteTagRepository>();
        services.AddScoped<ISettingsRepository, RemoteSettingsRepository>();
        services.AddScoped<IHotNavRepository, RemoteHotNavRepository>();
        services.AddScoped<INotificationRepository, RemoteNotificationRepository>();

        // ─── Sync service ───────────────────────────────────────────
        services.AddSingleton<ISyncService, SyncService>();

        return services;
    }

    /// <summary>
    /// Override service registrations from AddWinWorkCore() that use WinWorkDbContext directly.
    /// Call this AFTER AddWinWorkCore() to replace those services with remote implementations.
    /// </summary>
    public static IServiceCollection AddWinWorkRemoteServiceOverrides(this IServiceCollection services)
    {
        // These services normally inject WinWorkDbContext.
        // In remote mode, they need to use the API instead.
        // Re-registering replaces the earlier registration (last-in wins in .NET DI).
        services.AddScoped<IAppService>(sp =>
            new RemoteAppService(
                sp.GetRequiredService<IRemoteApiClient>(),
                sp.GetRequiredService<IWorkflowExecutor>(),
                sp.GetRequiredService<ILogger<RemoteAppService>>(),
                sp.GetService<IDataChangeNotifier>()));
        services.AddScoped<IAppStepService, RemoteAppStepService>();
        services.AddScoped<IAppTriggerService, RemoteAppTriggerService>();

        // RemoteComponentTypeService needs IServiceProvider for local component execution
        services.AddScoped<IComponentTypeService>(sp =>
            new RemoteComponentTypeService(
                sp.GetRequiredService<IRemoteApiClient>(),
                sp));

        services.AddScoped<IComponentInstanceService, RemoteComponentInstanceService>();

        return services;
    }

    /// <summary>
    /// Convenience method: registers everything needed for remote mode.
    /// Replaces both AddWinWorkDatabase() and the DbContext-dependent parts of AddWinWorkCore().
    /// </summary>
    public static IServiceCollection AddWinWorkRemoteFull(this IServiceCollection services, StorageConfigData config)
    {
        services.AddWinWorkRemote(config);      // Remote repos + API client
        services.AddWinWorkCore();              // Core services (will use remote repos)
        services.AddWinWorkRemoteServiceOverrides(); // Override DbContext-dependent services
        return services;
    }

    /// <summary>
    /// Register services for LocalWithSync mode (hybrid).
    /// Local SQLite repos remain primary (from AddWinWorkDatabase + AddWinWorkCore).
    /// This adds the API client, sync tracking, and sync service on top.
    /// </summary>
    public static IServiceCollection AddWinWorkSync(this IServiceCollection services, StorageConfigData config)
    {
        // ─── Storage configuration ──────────────────────────────────
        services.AddSingleton<IStorageConfiguration, StorageConfiguration>();

        // ─── HTTP client for sync API calls ─────────────────────────
        services.AddSingleton<IRemoteApiClient>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<WinWorkApiClient>>();
            var httpClient = config.UsePeerSync
                ? new HttpClient(WinWork.Core.PeerSync.PeerCertificatePin.CreateHandler(config.PeerFingerprint ?? "")) { Timeout = TimeSpan.FromSeconds(30) }
                : new HttpClient();
            var client = new WinWorkApiClient(httpClient, logger);
            if (!string.IsNullOrEmpty(config.ApiBaseUrl))
                client.SetBaseUrl(config.ApiBaseUrl);
            if (config.UsePeerSync)
                client.SetApiKeyProvider(() => sp.GetRequiredService<ISecretStorage>().RetrieveAsync(WinWork.Core.PeerSync.PeerSyncManager.CredentialKey(config.PeerInstanceId ?? "")));
            return client;
        });

        // ─── Sync tracking repository (uses local SQLite) ──────────
        services.AddScoped<ISyncTrackingRepository, SyncTrackingRepository>();

        // ─── Sync service ───────────────────────────────────────────
        services.AddSingleton<ISyncService, SyncService>();

        return services;
    }
}
