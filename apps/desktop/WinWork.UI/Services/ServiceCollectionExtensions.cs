using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.Services;

/// <summary>
/// Extension methods for registering UI services
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Register all UI-specific services
    /// </summary>
    public static IServiceCollection AddWinWorkUI(this IServiceCollection services)
    {
        // Register UI services and ViewModels
        services.AddSingleton<ViewModels.GlobalSearchViewModel>();
        services.AddSingleton<Views.GlobalSearchWindow>();
        services.AddSingleton<WindowStateService>();

        return services;
    }
}
