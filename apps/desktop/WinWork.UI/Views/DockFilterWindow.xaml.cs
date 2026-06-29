using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class DockFilterWindow : Window
{
    public event Action<Link>? ResultOpened;

    private List<Link> _allLinks = new();
    private CancellationTokenSource? _filterCts;
    private IDataChangeNotifier? _changeNotifier;

    public DockFilterWindow()
    {
        InitializeComponent();
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }

        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        // Only re-query the full list while the filter is actually on screen.
        if (!IsVisible) return;
        Dispatcher.BeginInvoke(new Action(() => _ = LoadLinksAsync()));
    }

    public void PositionNextToDock(double dockRight, double dockTop, double dockHeight)
    {
        Left = dockRight;
        Top = dockTop + (dockHeight - Height) / 2;

        var workArea = SystemParameters.WorkArea;
        if (Top + Height > workArea.Bottom)
            Top = workArea.Bottom - Height;
        if (Top < workArea.Top)
            Top = workArea.Top;
        if (Left + Width > workArea.Right)
            Left = workArea.Right - Width;
    }

    public async Task LoadLinksAsync()
    {
        FilterLoadingText.Visibility = Visibility.Visible;
        FilterResultsList.Visibility = Visibility.Collapsed;
        FilterNoResults.Visibility = Visibility.Collapsed;

        try
        {
            using var scope = (App.Current as App)?.Services?.CreateScope();
            var linkService = scope?.ServiceProvider.GetService<ILinkService>();
            if (linkService != null)
            {
                _allLinks = (await linkService.GetAllLinksAsync()).ToList();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"DockFilter: Failed to load links: {ex.Message}");
        }

        FilterLoadingText.Visibility = Visibility.Collapsed;
        ApplyFilters();
    }

    private void FilterSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        DebounceApplyFilters();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        ApplyFilters();
    }

    private void DebounceApplyFilters()
    {
        _filterCts?.Cancel();
        _filterCts = new CancellationTokenSource();
        var token = _filterCts.Token;

        Task.Delay(200, token).ContinueWith(_ =>
        {
            if (!token.IsCancellationRequested)
            {
                Dispatcher.Invoke(ApplyFilters);
            }
        }, TaskScheduler.Default);
    }

    private void ApplyFilters()
    {
        // Guard: during InitializeComponent, controls may not be initialized yet
        if (FilterResultsList == null || FilterNoResults == null || ResultCountText == null)
            return;

        if (_allLinks == null || _allLinks.Count == 0)
        {
            FilterNoResults.Visibility = Visibility.Visible;
            FilterResultsList.Visibility = Visibility.Collapsed;
            ResultCountText.Text = "0 items";
            return;
        }

        var filtered = _allLinks.AsEnumerable();

        // Text search filter
        var searchText = FilterSearchBox.Text?.Trim();
        if (!string.IsNullOrEmpty(searchText))
        {
            filtered = filtered.Where(l =>
                (l.Name != null && l.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase)) ||
                (l.Url != null && l.Url.Contains(searchText, StringComparison.OrdinalIgnoreCase)) ||
                (l.Description != null && l.Description.Contains(searchText, StringComparison.OrdinalIgnoreCase)));
        }

        // Type filters - only filter if at least one type is unchecked
        var typeMap = GetTypeCheckboxMap();
        var enabledTypes = typeMap.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToHashSet();
        if (enabledTypes.Count < typeMap.Count)
        {
            filtered = filtered.Where(l => enabledTypes.Contains(l.Type));
        }

        // Property filters
        if (ChkFavorites.IsChecked == true)
            filtered = filtered.Where(l => l.IsFavorite);
        if (ChkHotclicks.IsChecked == true)
            filtered = filtered.Where(l => l.IsHotclick);
        if (ChkStartWithWindows.IsChecked == true)
            filtered = filtered.Where(l => l.IsWinStartEnabled);
        if (ChkSystemTray.IsChecked == true)
            filtered = filtered.Where(l => !string.IsNullOrEmpty(l.TrayMenuPlacement));

        var results = filtered
            .OrderBy(l => l.Name)
            .Select(l => SearchResultItemViewModel.FromLink(l))
            .ToList();

        ResultCountText.Text = $"{results.Count} items";

        if (results.Count == 0)
        {
            FilterNoResults.Visibility = Visibility.Visible;
            FilterResultsList.Visibility = Visibility.Collapsed;
        }
        else
        {
            FilterNoResults.Visibility = Visibility.Collapsed;
            FilterResultsList.ItemsSource = results;
            FilterResultsList.Visibility = Visibility.Visible;
        }
    }

    private Dictionary<LinkType, CheckBox> GetTypeCheckboxMap()
    {
        return new Dictionary<LinkType, CheckBox>
        {
            { LinkType.Folder, ChkFolder },
            { LinkType.WebUrl, ChkWebUrl },
            { LinkType.FilePath, ChkFilePath },
            { LinkType.Application, ChkApplication },
            { LinkType.FolderPath, ChkFolderPath },
            { LinkType.WindowsStoreApp, ChkStoreApp },
            { LinkType.SystemLocation, ChkSystem },
            { LinkType.Notes, ChkNotes },
            { LinkType.Terminal, ChkTerminal },
            { LinkType.ToDo, ChkToDo },
            { LinkType.WebView, ChkWebView },
            { LinkType.Slideshow, ChkSlideshow },
            { LinkType.StickyNote, ChkStickyNote },
        };
    }

    private void SelectAllTypes_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in GetTypeCheckboxMap().Values)
            cb.IsChecked = true;
    }

    private void ClearAllTypes_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cb in GetTypeCheckboxMap().Values)
            cb.IsChecked = false;
    }

    private void FilterResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelected();
    }

    private void FilterResultsList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    private void OpenSelected()
    {
        if (FilterResultsList.SelectedItem is SearchResultItemViewModel result && result.Link != null)
        {
            ResultOpened?.Invoke(result.Link);
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }
}
