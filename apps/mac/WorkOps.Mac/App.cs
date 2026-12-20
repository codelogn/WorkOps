using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using WorkOps.Mac.Platform;
using WorkOps.Mac.Views;

namespace WorkOps.Mac;

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Resources["SystemAccentColor"] = Avalonia.Media.Color.Parse("#0A84FF");
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var process = new MacProcess();
            var workspace = new MacWorkspace(MacPaths.DatabasePath, process);
            var session = new MacSession(desktop, workspace, process);
            desktop.MainWindow = session.Main;
            session.Main.Opened += async (_, _) => await session.Main.Run(session.InitializeAsync);
            desktop.Exit += (_, _) => session.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
