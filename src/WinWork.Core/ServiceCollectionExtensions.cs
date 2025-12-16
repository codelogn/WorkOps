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
        services.AddScoped<INotificationService, NotificationService>();
        services.AddSingleton<ISystemTrayService, SystemTrayService>();
        services.AddSingleton<IGlobalHotkeysService, GlobalHotkeysService>();
        services.AddSingleton<IMcpServerService, McpServerService>();
    services.AddSingleton<HotNavsTrayService>();
    services.AddSingleton<HotclicksTrayService>();
    services.AddSingleton<UnifiedTrayService>();

        services.AddSingleton<IToastService, ToastService>();
        services.AddSingleton<ReminderService>();
        services.AddSingleton<CronSchedulerService>();

        return services;
    }
}
