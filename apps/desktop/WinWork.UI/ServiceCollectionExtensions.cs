using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.UI.Services;
using WinWork.UI.ViewModels;
using WinWork.UI.Views;

namespace WinWork.UI;

/// <summary>
/// Extension methods for registering UI services and ViewModels
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Register all UI services and ViewModels
    /// </summary>
    public static IServiceCollection AddWinWorkUI(this IServiceCollection services)
    {
        // Register UI services
        services.AddSingleton<IGlobalHotkeyService, GlobalHotkeyService>();
        services.AddSingleton<ITrayBarToggleService, TrayBarToggleService>();
        services.AddSingleton<IModalService, ModalService>();
        services.AddSingleton<IToolService, ToolService>();
        services.AddSingleton<IBrowserTabService, BrowserTabService>();
        
        // Register ViewModels
        services.AddTransient<GlobalSearchViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<TimesViewModel>();
        
        // Register Windows/Views
        services.AddTransient<GlobalSearchWindow>();
        services.AddTransient<TaskbarSearchBar>();
        services.AddTransient<TimesWindow>();
        services.AddTransient<ToolDockWindow>();
        services.AddTransient<Views.Apps.AppsManagementWindow>();
        
        return services;
    }
}