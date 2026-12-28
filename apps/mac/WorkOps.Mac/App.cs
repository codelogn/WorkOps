using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using WorkOps.Mac.Platform;
using WorkOps.Mac.Views;

namespace WorkOps.Mac;

public sealed class App : Application
{
    public const string ProductName = "WorkOps";
    private MacSession? _session;

    public override void Initialize()
    {
        // Avalonia.Native reads Name after Initialize for the macOS menu bar title and "Hide …" item;
        // without it macOS shows "Avalonia Application".
        Name = ProductName;
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://WorkOps.Mac/"))
            { Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml") });
        Styles.Add(new StyleInclude(new Uri("avares://WorkOps.Mac/"))
            { Source = new Uri("avares://WorkOps.Mac/Styles/WorkOpsTheme.axaml") });
        Resources["SystemAccentColor"] = Avalonia.Media.Color.Parse("#0A84FF");
        // Set before the native exporter runs (AfterSetup) so it adopts this menu instead of creating
        // "About Avalonia"; Avalonia appends Services, Hide WorkOps, Hide Others, Show All and Quit.
        NativeMenu.SetMenu(this, BuildAppMenu());
    }

    public NativeMenu BuildAppMenu()
    {
        var about = new NativeMenuItem("About " + ProductName);
        about.Click += (_, _) => MacErrorLog.Guard("About", () => _ = ShowAboutAsync());
        var settings = new NativeMenuItem("Settings…") { Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta) };
        settings.Click += (_, _) => MacErrorLog.Guard("Settings menu", () => { if (_session is { } s) _ = s.Main.Run(s.ShowSettingsAsync); });
        var main = new NativeMenuItem("Open Main Window") { Gesture = new KeyGesture(Key.D0, KeyModifiers.Meta) };
        main.Click += (_, _) => MacErrorLog.Guard("Open Main Window", () => _session?.ShowMain());
        return new NativeMenu { about, new NativeMenuItemSeparator(), settings, main };
    }

    private async Task ShowAboutAsync()
    {
        var about = new AboutWindow();
        if (_session?.Main is { IsVisible: true } owner) await about.ShowDialog(owner); else about.Show();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        MacErrorLog.InstallUiHandler();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var process = new MacProcess();
            var workspace = new MacWorkspace(MacPaths.DatabasePath, process);
            var session = _session = new MacSession(desktop, workspace, process)
                { StartHidden = MacLoginItem.IsBackgroundLaunch(desktop.Args) };
            if (session.StartHidden)
                // Started at login: initialise without showing the window; the menu bar icon brings it back.
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = session.Main.Run(session.InitializeAsync));
            else
            {
                desktop.MainWindow = session.Main;
                session.Main.Opened += async (_, _) => await session.Main.Run(session.InitializeAsync);
            }
            desktop.Exit += (_, _) => session.Dispose();
            // Safari's Share menu shortcut and the bookmarklet open workops://add links; Finder files arrive when
            // dropped on the Dock icon or chosen with Open With. Clicking the Dock icon brings the window back.
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
                activatable.Activated += (_, e) => MacErrorLog.Guard("Activation (" + e.Kind + ")", () =>
                {
                    switch (e)
                    {
                        case ProtocolActivatedEventArgs { Kind: ActivationKind.OpenUri } uri:
                            if (ShareRequest.FromUri(uri.Uri) is { } shared) session.EnqueueShare(shared);
                            break;
                        case FileActivatedEventArgs files:
                            foreach (var item in files.Files.Take(10))
                                if (item.TryGetLocalPath() is { } path && ShareRequest.FromPath(path, null) is { } file)
                                    session.EnqueueShare(file);
                            break;
                        case { Kind: ActivationKind.Reopen }:
                            session.ShowMain();
                            break;
                    }
                });
        }
        base.OnFrameworkInitializationCompleted();
    }
}
