using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.AI;
using WinWork.Core.AI.Providers;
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
        // Process-wide change hub so open windows refresh live after any edit (must be singleton).
        services.AddSingleton<IDataChangeNotifier, DataChangeNotifier>();
        services.AddScoped<WinWork.Core.Interfaces.ILinkService, LinkService>();
        services.AddScoped<QuickNoteService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddSingleton<IRecentItemsSource, WindowsRecentItemsSource>();
        services.AddSingleton<RecentItemsService>();
        services.AddScoped<IFeatureGateService, FeatureGateService>();
        services.AddScoped<ISampleDataSeedService, SampleDataSeedService>();
    services.AddScoped<IHotNavService, HotNavService>();
        services.AddScoped<ILinkOpenerService, LinkOpenerService>();
        services.AddScoped<IImportExportService, ImportExportService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddSingleton<ISystemTrayService, SystemTrayService>();
        services.AddSingleton<IGlobalHotkeysService, GlobalHotkeysService>();
        services.AddSingleton<IMcpServerService, McpServerService>();
        // Local API for the WorkOps browser extension (loopback only, pairing-key auth)
        services.AddSingleton<IBrowserBridgeService, WinWork.Core.BrowserBridge.BrowserBridgeService>();
    services.AddSingleton<HotNavsTrayService>();
    services.AddSingleton<HotclicksTrayService>();
    services.AddSingleton<UnifiedTrayService>();

        services.AddSingleton<IToastService, ToastService>();
        services.AddSingleton<ReminderService>();
        services.AddSingleton<CronSchedulerService>();
        
        // Apps Management services
        services.AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>();
        services.AddSingleton<AutoMigrationService>();
        services.AddSingleton<IStartupUpgradeService, StartupUpgradeService>();
        services.AddScoped<IInstallationDiagnosticsService, InstallationDiagnosticsService>();
        services.AddScoped<IAppService, AppService>();
        services.AddScoped<IComponentTypeService, ComponentTypeService>();
        services.AddScoped<IComponentInstanceService, ComponentInstanceService>();
        services.AddScoped<IAppStepService, AppStepService>();
        services.AddScoped<IAppTriggerService, AppTriggerService>();
        services.AddSingleton<ICronSchedulerService, AppCronSchedulerService>();
        services.AddSingleton<AppHotkeyService>();
        services.AddScoped<ITieredSettingsService, TieredSettingsService>();
        
        // Workflow execution services
        services.AddSingleton<IExpressionEvaluator, ExpressionEvaluator>();
        services.AddSingleton<IComponentExecutorFactory, ComponentExecutorFactory>();
        services.AddScoped<IWorkflowExecutor, WorkflowExecutor>();

        // Terminals services
        services.AddSingleton<ISecretStorage, WindowsCredentialManagerStorage>();
        services.AddSingleton<ITerminalDependencyService, TerminalDependencyService>();
        services.AddSingleton<ShellContextMenuService>();

        // Link Rule Engine
        services.AddScoped<ILinkRuleService, LinkRuleService>();
        services.AddSingleton<IContentFetcher, ContentFetcher>();
        services.AddSingleton<IRuleActionExecutor, RuleActionExecutor>();
        services.AddSingleton<ILinkRuleEngine, LinkRuleEngine>();
        services.AddSingleton<EventAutomationEvaluator>();

        // AI Chat services
        services.AddSingleton<McpToolClient>();
        services.AddScoped<IWinWorkToolRegistry, WinWorkToolRegistry>();
        services.AddScoped<DirectToolBackend>();
        services.AddScoped<McpBridgeToolBackend>();
        services.AddScoped<IChatToolBackendFactory, ChatToolBackendFactory>();
        services.AddScoped<IChatOrchestratorService, ChatOrchestratorService>();
        services.AddScoped<ILlmProviderFactory, LlmProviderFactory>();

        return services;
    }
}
