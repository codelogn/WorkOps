using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac.Views;

/// <summary>One page of Settings: its sidebar label, icon, search words and content.</summary>
public sealed record SettingsSection(string Title, string Icon, string Keywords, Control Content);

/// <summary>
/// Settings with a left sidebar of sections, like macOS System Settings and the Windows WorkOps settings tree.
/// The search box above the sidebar narrows it to the sections that mention what was typed.
/// </summary>
public sealed class SettingsWindow : GlassWindow
{
    private MacPreferences _current;
    private readonly DebouncedAppearanceSaver? _appearanceSaver;
    private readonly ContentControl _page = new();
    private readonly Dictionary<SettingsSection, ScrollViewer> _pages = new();
    public AppearancePanel Appearance { get; }
    public IReadOnlyList<SettingsSection> Sections { get; }
    public ListBox Sidebar { get; } = new() { Name = "SettingsSections", Width = 196, Background = Brushes.Transparent };
    public TextBox SectionSearch { get; } = Ui.Search("Search settings");
    public SettingsSection? SelectedSection => (Sidebar.SelectedItem as ListBoxItem)?.Tag as SettingsSection;

    /// <param name="preview">Applies a changed appearance to every open window; defaults to this window only.</param>
    /// <param name="persistAppearance">Saves transparency/colour shortly after each change, like the Windows slider.</param>
    public SettingsWindow(MacWorkspace workspace, MacPreferences preferences, Func<MacPreferences, Task> save,
        Action<MacPreferences>? preview = null, Func<int, string, Task>? persistAppearance = null,
        TimeSpan? persistDelay = null, MacLoginItem? loginItem = null)
    {
        Title = "Settings"; Width = 800; Height = 740;
        _current = preferences;
        Appearance = new AppearancePanel(preferences.Opacity, preferences.BackgroundColor, MacAppearance.CurrentDefaultOpacity);
        if (persistAppearance != null)
        {
            _appearanceSaver = new DebouncedAppearanceSaver(persistAppearance, persistDelay);
            _appearanceSaver.Saved += error => Dispatcher.UIThread.Post(() =>
            {
                Status.Classes.Remove("error");
                if (error == null) Status.Text = "Appearance saved.";
                else { Status.Text = "Appearance not saved: " + error.Message; Status.Classes.Add("error"); }
            });
            Closed += (_, _) => _ = _appearanceSaver.FlushAsync();
        }
        Appearance.Changed += (opacity, color) =>
        {
            _current = _current with { Opacity = opacity, BackgroundColor = color };
            if (preview != null) preview(_current); else ApplyAppearance(_current);
            _appearanceSaver?.Schedule(opacity, color);
        };
        var shortcut = Ui.Input("Cmd+Option+N", preferences.Shortcut);
        var searchShortcut = Ui.Input(MacPreferences.DefaultSearchShortcut, preferences.SearchShortcut);
        searchShortcut.Name = "SearchShortcut";
        var city = Ui.Input("City name", preferences.City);
        var unit = new ComboBox { ItemsSource = new[] { "C", "F" }, SelectedItem = preferences.Unit,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var websites = new CheckBox { Content = "Include Chrome and Edge website history",
            IsChecked = preferences.IncludeWebsites };
        var tray = new CheckBox { Content = "Show WorkOps in the menu bar", IsChecked = preferences.TrayEnabled };
        var weather = new CheckBox { Content = "Show weather widget at launch", IsChecked = preferences.WeatherEnabled };
        var recent = new CheckBox { Content = "Show recent items widget at launch", IsChecked = preferences.RecentEnabled };
        var terminalApp = Ui.Input("Terminal", preferences.TerminalApp);
        // Applies at once, like LAN sync: the login item is a file on this Mac, not a shared setting.
        var login = new CheckBox { Content = "Start WorkOps when you log in",
            IsChecked = loginItem?.IsEnabled == true, IsEnabled = loginItem != null, Name = "StartAtLogin" };
        login.IsCheckedChanged += (_, _) =>
        {
            if (loginItem == null || login.IsChecked == loginItem.IsEnabled) return;
            try
            {
                loginItem.SetEnabled(login.IsChecked == true);
                Status.Classes.Remove("error");
                Status.Text = login.IsChecked == true
                    ? "WorkOps will start in the menu bar when you log in. macOS lists it under Login Items."
                    : "WorkOps will no longer start when you log in.";
            }
            catch (Exception ex)
            {
                login.IsChecked = loginItem.IsEnabled; // Never leave it ticked when nothing was set up.
                Status.Text = "Login item not changed: " + ex.Message; Status.Classes.Add("error");
            }
        };
        var path = Ui.Input("Absolute folder path for a new Hot Nav");
        var addNav = Ui.Button("Add Hot Nav folder", () => _ = Run(async () =>
        {
            await workspace.AddHotNavAsync(path.Text ?? "");
            path.Clear(); Status.Text = "Hot Nav added to the menu bar.";
        }));
        var peerPanel = new PeerSyncPanel(workspace.PeerSync);
        Closed += (_, _) => peerPanel.Close();

        var bookmarklet = new TextBox { Text = ShareRequest.Bookmarklet, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, Name = "Bookmarklet" };
        var copyBookmarklet = Ui.Button("Copy bookmarklet", () => _ = Run(async () =>
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(ShareRequest.Bookmarklet);
            Status.Text = "Bookmarklet copied. In Safari, add any page to Favorites, then edit its address and paste.";
        }));
        var openShortcuts = Ui.Button("Open Shortcuts", () => _ = Run(async () =>
        {
            if (Launcher is not { } launcher || !await launcher.LaunchUriAsync(new Uri("shortcuts://create-shortcut")))
                throw new InvalidOperationException("Shortcuts could not be opened.");
        }));

        Sections =
        [
            new("General", Icons.Settings, "start login launch startup menu bar tray hot nav folder background", Page("General",
                Ui.Text("Startup", 17), login,
                Ui.Text("WorkOps opens quietly in the menu bar, so its shortcuts, reminders and shared library are always there. macOS lists it under System Settings → General → Login Items; if WorkOps doesn't start although this is on, check that it is allowed there.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Menu bar", 17), tray,
                Ui.Text("The menu bar icon shows a sync light and when this Mac last synced.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Hot Navs", 17), path, addNav,
                Ui.Text("Folders open on click. Native macOS menus do not support the Windows hover flyout. Manage every Hot Nav from Hot Navs in the sidebar.", 12, Ui.Muted))),
            new("Appearance", Icons.Star, "appearance theme colour color transparency opacity background glass", Page("Appearance", Appearance)),
            new("Shortcuts", Icons.Timer, "shortcut hotkey keyboard quick notes search global spotlight", Page("Keyboard shortcuts",
                Ui.Field("Quick Notes", shortcut),
                Ui.Field("Search WorkOps", searchShortcut),
                Ui.Text("Search opens a box over any app: type, then Return to open the item, Esc to close.", 12, Ui.Muted),
                Ui.Text("Cmd, Option, Ctrl, Shift + a letter, digit, Space or F1–F12. No Accessibility permission needed.", 12, Ui.Muted))),
            new("Widgets & privacy", Icons.Cloud, "weather city unit recent items history chrome edge privacy widget", Page("Widgets & privacy",
                Ui.Text("Weather", 17), Ui.Field("City", city), Ui.Field("Temperature unit", unit), weather,
                Ui.Rule(), Ui.Text("Recent items", 17), recent, websites,
                Ui.Text("History is read locally, on refresh, only with this option enabled. No Safari access.", 12, Ui.Muted))),
            new("Terminal & servers", Icons.Open, "terminal iterm ghostty warp ssh rdp server password keychain", Page("Terminal & servers",
                Ui.Field("Terminal app for Terminal, workspace and SSH server items", terminalApp),
                Ui.Text("Terminal by default. iTerm, Ghostty, Warp or the path of another .app also work if they open .command files.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Server passwords", 17),
                Ui.Text("Passwords you save on Server items are kept in your Mac Keychain. SSH items sign in with them without asking; RDP items put the password on the clipboard for 60 seconds so you can paste it into Windows App.", 12, Ui.Muted),
                Ui.Text("To bring passwords saved on Windows, turn on password sharing on that PC, then use Copy server passwords under LAN sync → More options.", 12, Ui.Muted))),
            new("Share menu", Icons.External, "share safari finder bookmarklet shortcuts save link file dock", Page("Save from other apps",
                Ui.Text("Finder", 17),
                Ui.Text("Drop files or folders on the WorkOps icon in the Dock, or choose Open With → WorkOps. WorkOps asks where to save each one.", 12, Ui.Muted),
                Ui.Rule(), Ui.Text("Safari Share menu", 17),
                Ui.Text("In Shortcuts, make a shortcut: add Receive URLs from Share Sheet, then URL Encode (Shortcut Input), then Open URLs with workops://add?url= followed by the encoded text. In its details, turn on Show in Share Sheet. It then appears in Safari's Share menu.", 12, Ui.Muted),
                openShortcuts,
                Ui.Rule(), Ui.Text("Bookmarklet", 17),
                Ui.Text("Works in any browser's Favorites or bookmarks bar: one click saves the page you're on.", 12, Ui.Muted),
                bookmarklet, copyBookmarklet,
                Ui.Text("Nothing is saved until you press Save in the Save to WorkOps window, so a web page can't add items by itself.", 12, Ui.Muted))),
            new("LAN sync", Icons.Refresh, "lan sync network test connection pair code peer share devices conflicts password sync now", peerPanel),
            new("Data", Icons.Folder, "database data backup file sqlite path", Page("Data",
                Ui.Text("Database", 17), Ui.Text(workspace.DatabasePath, 12, Ui.Muted),
                Ui.Text("Back up this file before replacing your library. Windows-only features remain unavailable.", 12, Ui.Muted)))
        ];
        Sidebar.SelectionChanged += (_, _) =>
        {
            if (SelectedSection is not { } section) return;
            // One scroller per section, reused: a control can only sit in one parent at a time.
            if (!_pages.TryGetValue(section, out var page))
                _pages[section] = page = new ScrollViewer { Content = section.Content, Padding = new Thickness(0, 0, 12, 0) };
            _page.Content = page;
        };
        SectionSearch.TextChanged += (_, _) => FillSidebar();
        FillSidebar();

        var side = new DockPanel { Margin = new Thickness(0, 0, 18, 0) };
        SectionSearch.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(SectionSearch, Dock.Top);
        side.Children.Add(SectionSearch); side.Children.Add(Sidebar);
        var body = new Grid { ColumnDefinitions = new("Auto,*") };
        body.Children.Add(side);
        Grid.SetColumn(_page, 1); body.Children.Add(_page);
        Content = Frame("Make it yours", "Changes use the shared WorkOps settings database.",
            body,
            Ui.Button("Save settings", () => _ = Run(async () =>
            {
                if (!Appearance.IsColorValid)
                    throw new ArgumentException("Fix the background color (#RRGGBB or #AARRGGBB) before saving.");
                if (_appearanceSaver != null) await _appearanceSaver.FlushAsync();
                await save(new(Appearance.Opacity, Appearance.Color,
                    shortcut.Text ?? "", city.Text ?? "", unit.SelectedItem as string ?? "C",
                    websites.IsChecked == true, tray.IsChecked == true,
                    weather.IsChecked == true, recent.IsChecked == true, terminalApp.Text ?? "", searchShortcut.Text ?? ""));
                Status.Text = "Settings saved.";
            }), true));
    }

    private static Control Page(string title, params Control[] controls)
    {
        var stack = Ui.Stack(controls);
        stack.Children.Insert(0, Ui.Text(title, 20));
        return stack;
    }

    /// <summary>Sections whose title or keywords contain every typed word.</summary>
    public static IReadOnlyList<SettingsSection> Filter(IEnumerable<SettingsSection> sections, string? query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return sections.Where(s => words.All(w => (s.Title + " " + s.Keywords).Contains(w, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    private void FillSidebar()
    {
        var keep = SelectedSection;
        var shown = Filter(Sections, SectionSearch.Text);
        Sidebar.ItemsSource = shown.Select(s => new ListBoxItem
        {
            Tag = s, Padding = new Thickness(10, 7),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { Ui.Icon(s.Icon, 15), new TextBlock { Text = s.Title, VerticalAlignment = VerticalAlignment.Center } } }
        }).ToArray();
        var index = keep == null ? -1 : shown.ToList().IndexOf(keep);
        Sidebar.SelectedIndex = shown.Count == 0 ? -1 : Math.Max(index, 0);
    }

    /// <summary>Shows a section by its sidebar title (clears the search if it hides that section).</summary>
    public void SelectSection(string title)
    {
        if (!Filter(Sections, SectionSearch.Text).Any(s => s.Title == title))
        {
            SectionSearch.Text = "";
            FillSidebar(); // TextChanged arrives later on the dispatcher; refill now so the section can be picked.
        }
        var items = Sidebar.ItemsSource?.Cast<ListBoxItem>().ToList() ?? [];
        Sidebar.SelectedIndex = items.FindIndex(i => (i.Tag as SettingsSection)?.Title == title);
    }
}
