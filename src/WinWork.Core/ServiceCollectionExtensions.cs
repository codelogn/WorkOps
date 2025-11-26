using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Services;
using WinWork.Core.Interfaces;

namespace WinWork.Core;

/// <summary>
/// Extension methods for registering core services
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Register all core business logic services
    /// </summary>
    public static IServiceCollection AddWinWorkCore(this IServiceCollection services)
    {
        // Register services
        services.AddScoped<WinWork.Core.Interfaces.ILinkService, LinkService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<ISettingsService, SettingsService>();
    services.AddScoped<IHotNavService, HotNavService>();
        services.AddScoped<ILinkOpenerService, LinkOpenerService>();
        services.AddScoped<IImportExportService, ImportExportService>();
        services.AddSingleton<ISystemTrayService, SystemTrayService>();
        services.AddSingleton<IGlobalHotkeysService, GlobalHotkeysService>();
        services.AddSingleton<IMcpServerService, McpServerService>();
    services.AddSingleton<HotNavsTrayService>(provider => 
        new HotNavsTrayService(
            provider.GetRequiredService<IHotNavService>(),
            provider.GetRequiredService<WinWork.Core.Interfaces.ILinkService>(),
            provider.GetRequiredService<ILinkOpenerService>(),
            provider.GetRequiredService<ITagService>()
        ));
    services.AddSingleton<HotclicksTrayService>();
    services.AddSingleton<UnifiedTrayService>();

        return services;
    }
}
