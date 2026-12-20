using Avalonia.Controls;
using Avalonia.Layout;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

public sealed class SettingsWindow : GlassWindow
{
    public SettingsWindow(MacWorkspace workspace, MacPreferences preferences, Func<MacPreferences, Task> save)
    {
        Title = "Settings"; Width = 570; Height = 740;
        var opacity = new NumericUpDown { Minimum = 10, Maximum = 100, Value = preferences.Opacity };
        var color = Ui.Input("#2B2D30", preferences.BackgroundColor);
        var shortcut = Ui.Input("Cmd+Option+N", preferences.Shortcut);
        var city = Ui.Input("City name", preferences.City);
        var unit = new ComboBox { ItemsSource = new[] { "C", "F" }, SelectedItem = preferences.Unit,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var websites = new CheckBox { Content = "Include Chrome and Edge website history",
            IsChecked = preferences.IncludeWebsites };
        var tray = new CheckBox { Content = "Show WorkOps in the menu bar", IsChecked = preferences.TrayEnabled };
        var weather = new CheckBox { Content = "Show weather widget at launch", IsChecked = preferences.WeatherEnabled };
        var recent = new CheckBox { Content = "Show recent items widget at launch", IsChecked = preferences.RecentEnabled };
        var path = Ui.Input("Absolute folder path for a new Hot Nav");
        var addNav = Ui.Button("Add Hot Nav folder", () => _ = Run(async () =>
        {
            await workspace.AddHotNavAsync(path.Text ?? "");
            path.Clear(); Status.Text = "Hot Nav added to the menu bar.";
        }));
        var peerPanel = new PeerSyncPanel(workspace.PeerSync);
        Closed += (_, _) => peerPanel.Close();
        var form = new TabControl { Items =
        {
            new TabItem { FontSize = 14, Header = "Appearance", Content = new ScrollViewer { Content = Ui.Stack(
                Ui.Text("Appearance", 17), Ui.Field("Background opacity (%)", opacity), Ui.Field("Background color", color),
                Ui.Text("Acrylic → blur → transparent, depending on macOS support.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Quick notes", 17), Ui.Field("Global shortcut", shortcut),
                Ui.Text("Cmd, Option, Ctrl, Shift + a letter, digit, Space or F1–F12. No Accessibility permission needed.", 12, Ui.Muted)) } },
            new TabItem { FontSize = 14, Header = "Widgets & privacy", Content = new ScrollViewer { Content = Ui.Stack(
                Ui.Text("Weather", 17), Ui.Field("City", city), Ui.Field("Temperature unit", unit), weather,
                Ui.Rule(), Ui.Text("Recent items", 17), recent, websites,
                Ui.Text("History is read locally, on refresh, only with this option enabled. No Safari access.", 12, Ui.Muted)) } },
            new TabItem { FontSize = 14, Header = "Menu bar & data", Content = new ScrollViewer { Content = Ui.Stack(
                Ui.Text("Menu bar", 17), tray, path, addNav,
                Ui.Text("Folders open on click. Native macOS menus do not support the Windows hover flyout.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Database", 17), Ui.Text(workspace.DatabasePath, 12, Ui.Muted),
                Ui.Text("Back up this file before replacing your library. Windows-only features remain unavailable.", 12, Ui.Muted)) } }
            ,new TabItem { FontSize = 14, Header = "LAN sync", Content = new ScrollViewer
                { Content = peerPanel } }
        }};
        Content = Frame("Make it yours", "Changes use the shared WorkOps settings database.",
            form,
            Ui.Button("Save settings", () => _ = Run(async () =>
            {
                await save(new((int)(opacity.Value ?? 95), color.Text ?? "#2B2D30",
                    shortcut.Text ?? "", city.Text ?? "", unit.SelectedItem as string ?? "C",
                    websites.IsChecked == true, tray.IsChecked == true,
                    weather.IsChecked == true, recent.IsChecked == true));
                Status.Text = "Settings saved.";
            }), true));
    }
}
