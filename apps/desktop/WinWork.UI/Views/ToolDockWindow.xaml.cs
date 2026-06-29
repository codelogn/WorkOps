using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class ToolDockWindow : Window
{
    private bool _isExpanded;
    private readonly double _collapsedWidth = 10;
    private readonly double _expandedWidth = 280;
    private readonly TimeSpan _animationDuration = TimeSpan.FromMilliseconds(200);
    private List<SearchResultItemViewModel> _builtInTools = [];
    private List<SearchResultItemViewModel> _customTools = [];
    private IDataChangeNotifier? _changeNotifier;

    public ToolDockWindow()
    {
        InitializeComponent();
        ApplyConsistentStyling();
        PositionOnScreenEdge();
        Loaded += ToolDockWindow_Loaded;

        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        // ToolDock shows custom tools (links placed in "ToolDock") — refresh on any link change.
        Dispatcher.BeginInvoke(new Action(() => _ = RefreshDataAsync()));
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch
        {
        }
    }

    private void PositionOnScreenEdge()
    {
        var workArea = SystemParameters.WorkArea;
        Left = 250;
        Top = workArea.Top;
        Width = _expandedWidth + _collapsedWidth;
        Height = workArea.Height;
    }

    private async void ToolDockWindow_Loaded(object sender, RoutedEventArgs e)
    {
        DockPanel.Width = 0;
        await RefreshDataAsync();
    }

    private void Dock_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_isExpanded) return;
        _isExpanded = true;

        var expandAnim = new DoubleAnimation(_expandedWidth, _animationDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        DockPanel.BeginAnimation(WidthProperty, expandAnim);
        SetDockLabelsVisibility(Visibility.Visible);
        _ = RefreshDataAsync();
    }

    private void Dock_MouseLeave(object sender, MouseEventArgs e)
    {
        CollapseDock();
    }

    private void CollapseDock()
    {
        if (!_isExpanded) return;
        _isExpanded = false;

        var collapseAnim = new DoubleAnimation(0, _animationDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        DockPanel.BeginAnimation(WidthProperty, collapseAnim);
        SetDockLabelsVisibility(Visibility.Collapsed);
        ToolSearchBox.Text = string.Empty;
    }

    private void SetDockLabelsVisibility(Visibility visibility)
    {
        DockTitle.Visibility = visibility;
        DockSearchBorder.Visibility = visibility;
        DockCloseLbl.Visibility = visibility;
        BuiltInToolsHeader.Visibility = _builtInTools.Count > 0 ? visibility : Visibility.Collapsed;
        BuiltInToolsList.Visibility = _builtInTools.Count > 0 ? visibility : Visibility.Collapsed;
        CustomToolsHeader.Visibility = _customTools.Count > 0 ? visibility : Visibility.Collapsed;
        CustomToolsList.Visibility = _customTools.Count > 0 ? visibility : Visibility.Collapsed;
    }

    public async Task RefreshDataAsync()
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            var toolService = services.GetRequiredService<IToolService>();
            var linkService = services.GetRequiredService<ILinkService>();

            var tools = await toolService.GetBuiltInToolsAsync();
            var customTools = (await linkService.GetByMenuPlacementAsync("ToolDock")).ToList();

            _builtInTools = tools.Select(SearchResultItemViewModel.FromTool).ToList();
            _customTools = customTools.Select(l => SearchResultItemViewModel.FromLink(l)).ToList();

            ApplySearchFilter(ToolSearchBox.Text);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ToolDock refresh error: {ex.Message}");
        }
    }

    private void ToolSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplySearchFilter(ToolSearchBox.Text);
    }

    private void ApplySearchFilter(string? searchText)
    {
        var term = searchText?.Trim();

        var filteredBuiltIn = string.IsNullOrWhiteSpace(term)
            ? _builtInTools
            : _builtInTools.Where(item => item.MatchesSearch(term!)).ToList();

        var filteredCustom = string.IsNullOrWhiteSpace(term)
            ? _customTools
            : _customTools.Where(item => item.MatchesSearch(term!)).ToList();

        BuiltInToolsList.ItemsSource = filteredBuiltIn;
        CustomToolsList.ItemsSource = filteredCustom;
        BuiltInToolsHeader.Visibility = filteredBuiltIn.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BuiltInToolsList.Visibility = filteredBuiltIn.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CustomToolsHeader.Visibility = filteredCustom.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CustomToolsList.Visibility = filteredCustom.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ToolItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is SearchResultItemViewModel item)
        {
            await ExecuteItemAsync(item);
        }
    }

    private async Task ExecuteItemAsync(SearchResultItemViewModel item)
    {
        try
        {
            var services = (App.Current as App)?.Services;
            if (services == null) return;

            var linkOpenerService = services.GetRequiredService<ILinkOpenerService>();
            var toolService = services.GetRequiredService<IToolService>();
            await item.ExecuteAsync(linkOpenerService, toolService);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ToolDock execution error: {ex.Message}");
        }
    }

    private async void ToolSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var term = ToolSearchBox.Text ?? string.Empty;
            var firstItem = _builtInTools.Concat(_customTools).FirstOrDefault(item => item.MatchesSearch(term));
            if (firstItem != null)
            {
                await ExecuteItemAsync(firstItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ToolSearchBox.Text = string.Empty;
            e.Handled = true;
        }
    }

    private void DockClose_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Application.Current.ShutdownMode == ShutdownMode.OnExplicitShutdown ||
            !Application.Current.Windows.OfType<MainWindow>().Any())
        {
            if (_changeNotifier != null)
                _changeNotifier.LinkChanged -= OnLinkChanged;
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        Hide();
    }
}