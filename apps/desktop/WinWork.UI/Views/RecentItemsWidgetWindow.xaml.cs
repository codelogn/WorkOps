using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class RecentItemsWidgetWindow : Window
{
    private readonly ISettingsService _settings;
    private readonly RecentItemsService _recent;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _ready;
    private bool _refreshing;
    private bool _closed;
    private int _privacyVersion;

    private sealed record Row(RecentItem Item, string Icon, string Time);

    public RecentItemsWidgetWindow()
    {
        InitializeComponent();
        var services = ((App)Application.Current).Services!;
        _settings = services.GetRequiredService<ISettingsService>();
        _recent = services.GetRequiredService<RecentItemsService>();
        WindowTracking.Track(this, "RecentItemsWidget");
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => await InitializeAsync();
        IsVisibleChanged += async (_, _) =>
        {
            if (!_ready) return;
            if (IsVisible) { _timer.Start(); await RefreshAsync(); }
            else _timer.Stop();
        };
        Closed += (_, _) => { _closed = true; _timer.Stop(); };
    }

    private async Task InitializeAsync()
    {
        try
        {
            SitesEnabled.IsChecked = await _settings.GetSettingAsync<bool>("RecentItems.IncludeWebsites") == true;
            var mode = WidgetDisplayMode.Parse(await _settings.GetSettingAsync("Widget.RecentItems.Mode"));
            DisplayMode.SelectedIndex = mode == "Normal" ? 0 : mode == "Topmost" ? 1 : 2;
            var left = await _settings.GetSettingAsync("RecentItems.Left");
            var top = await _settings.GetSettingAsync("RecentItems.Top");
            var area = SystemParameters.WorkArea;
            Left = double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)
                ? Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - Width)) : area.Left + 30;
            Top = double.TryParse(top, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && double.IsFinite(y)
                ? Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - Height)) : area.Top + 70;
            await ApplyAppearanceAsync();
            WidgetDisplayMode.Apply(this, mode);
            _ready = true;
            _timer.Start();
            await RefreshAsync();
        }
        catch (Exception ex) { FileLogger.LogException(ex, "RecentItemsWidget.Initialize"); }
    }

    private async Task ApplyAppearanceAsync()
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(
                await _settings.GetSettingAsync("BackgroundColor") ?? "#FF2B2D30");
            var opacity = await _settings.GetSettingAsync<int>("BackgroundOpacity") ?? 95;
            color.A = (byte)(255 * Math.Clamp(opacity, 10, 100) / 100);
            MainBorder.Background = new SolidColorBrush(color);
        }
        catch (Exception ex) { FileLogger.LogException(ex, "RecentItemsWidget.Appearance"); }
    }

    private async Task RefreshAsync()
    {
        if (!_ready || _refreshing || _closed) return;
        _refreshing = true;
        var includeSites = SitesEnabled.IsChecked == true;
        var version = _privacyVersion;
        try
        {
            var items = await Task.Run(() => _recent.Read(includeSites));
            if (_closed || version != _privacyVersion) return;
            var now = DateTimeOffset.UtcNow;
            Row[] Rows(RecentItemKind kind, string icon) => items.Where(i => i.Kind == kind)
                .Select(i => new Row(i, icon, RecentItemsService.RelativeTime(i.AccessedAt, now))).ToArray();
            FilesList.ItemsSource = Rows(RecentItemKind.File, "\uE8A5");
            AppsList.ItemsSource = Rows(RecentItemKind.App, "\uE71D");
            SitesList.ItemsSource = Rows(RecentItemKind.Site, "\uE774");
            Status.Text = $"{FilesList.Items.Count} files · {AppsList.Items.Count} apps · {SitesList.Items.Count} sites\n"
                + (includeSites ? "History unavailable? Try again after closing your browser."
                    : "Sites are off. Only items recorded by Windows appear.");
        }
        catch (Exception ex)
        {
            Status.Text = "Recent items are unavailable. Try Refresh.";
            FileLogger.LogException(ex, "RecentItemsWidget.Refresh");
        }
        finally
        {
            _refreshing = false;
            if (!_closed && version != _privacyVersion) _ = RefreshAsync();
        }
    }

    private async void SitesEnabled_Click(object sender, RoutedEventArgs e)
    {
        ++_privacyVersion;
        SitesList.ItemsSource = null;
        try
        {
            await _settings.SetSettingAsync("RecentItems.IncludeWebsites", SitesEnabled.IsChecked == true);
            await RefreshAsync();
        }
        catch (Exception ex) { FileLogger.LogException(ex, "RecentItemsWidget.Privacy"); }
    }

    private async void DisplayMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || DisplayMode.SelectedItem is not ComboBoxItem item) return;
        var mode = item.Content.ToString()!;
        try
        {
            await _settings.SetSettingAsync("Widget.RecentItems.Mode", mode);
            WidgetDisplayMode.Apply(this, mode);
        }
        catch (Exception ex) { FileLogger.LogException(ex, "RecentItemsWidget.DisplayMode"); }
    }

    private async void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not TextBlock || e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        try
        {
            await _settings.SetSettingAsync("RecentItems.Left", Left.ToString(CultureInfo.InvariantCulture));
            await _settings.SetSettingAsync("RecentItems.Top", Top.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) { FileLogger.LogException(ex, "RecentItemsWidget.Position"); }
    }

    private void OpenItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Row row }) return;
        try { Process.Start(new ProcessStartInfo(row.Item.Target) { UseShellExecute = true }); }
        catch { Status.Text = "Could not open this item. It may have moved or been removed."; }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await ApplyAppearanceAsync();
        await RefreshAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
