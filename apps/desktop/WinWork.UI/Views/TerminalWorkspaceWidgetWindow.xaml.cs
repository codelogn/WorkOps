using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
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

public class WorkspaceWidgetItem
{
    public required Link Link { get; init; }
    public required string Display { get; init; }
    public required string Summary { get; init; }
    public required string SearchIndex { get; init; }
}

/// <summary>
/// View model for a single terminal profile in tree view.
/// </summary>
public class ProfileTreeItem
{
    public required TerminalProfile Profile { get; init; }
    public required Link ParentLink { get; init; }
    public string Name => Profile.Name;
    public string Icon => Profile.Mode == TerminalProfileMode.SSH ? "🌐" : "💻";
    public string Detail
    {
        get
        {
            if (Profile.Mode == TerminalProfileMode.SSH && Profile.Ssh != null)
                return $"{Profile.Ssh.Username}@{Profile.Ssh.Host}:{Profile.Ssh.Port}";
            if (Profile.Mode == TerminalProfileMode.Local && Profile.Local != null)
            {
                var shell = Profile.Local.Shell.ToString();
                var dir = Profile.Local.StartupDirectory;
                return string.IsNullOrWhiteSpace(dir) ? shell : $"{shell} • {dir}";
            }
            return Profile.Mode.ToString();
        }
    }
}

/// <summary>
/// View model for a workspace node in tree view (parent with child profiles).
/// </summary>
public class WorkspaceTreeItem : INotifyPropertyChanged
{
    private bool _isExpanded = true;

    public required Link Link { get; init; }
    public required string WorkspaceName { get; init; }
    public required string Summary { get; init; }
    public required ObservableCollection<ProfileTreeItem> Profiles { get; init; }
    public required string SearchIndex { get; init; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class TerminalWorkspaceWidgetWindow : Window
{
    private const string SearchPlaceholderText = "Search server or workspace...";
    private readonly ObservableCollection<WorkspaceWidgetItem> _workspaceItems = new();
    private readonly ObservableCollection<WorkspaceTreeItem> _treeItems = new();
    private bool _isTreeView;
    private IDataChangeNotifier? _changeNotifier;

    public TerminalWorkspaceWidgetWindow()
    {
        InitializeComponent();
        WinWork.UI.Utils.WindowTracking.Track(this, "TerminalWidget");
        WorkspaceList.ItemsSource = _workspaceItems;
        TreeItemsControl.ItemsSource = _treeItems;
        SearchBox.Text = SearchPlaceholderText;
        SearchBox.Foreground = System.Windows.Media.Brushes.LightGray;

        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        // Rebuild when a Terminals workspace is added/edited elsewhere, or on any delete.
        if (e.Kind != DataChangeKind.Deleted && e.Link?.Type != LinkType.Terminals) return;
        Dispatcher.BeginInvoke(new Action(RefreshWorkspaces));
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged -= OnLinkChanged;
        base.OnClosed(e);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _ = RestoreStateAsync();
        Topmost = false;
        RefreshWorkspaces();
        try
        {
            var svc = (App.Current as App)?.Services?.GetService<ISettingsService>();
            WindowStylingHelper.ApplyConsistentStyling(this, svc);
        }
        catch { }
    }

    public async void RefreshWorkspaces()
    {
        try
        {
            var linkService = ((App?)App.Current)?.Services?.GetService<ILinkService>();
            if (linkService == null)
                return;

            var allLinks = await linkService.GetAllLinksAsync();
            var terminalsLinks = allLinks.Where(l => l.Type == LinkType.Terminals).ToList();

            _workspaceItems.Clear();
            _treeItems.Clear();

            foreach (var link in terminalsLinks.OrderBy(l => l.SortOrder))
            {
                var config = TerminalsConfig.FromJson(link.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
                var sshCount = config.Profiles.Count(p => p.Mode == TerminalProfileMode.SSH);
                var localCount = config.Profiles.Count(p => p.Mode == TerminalProfileMode.Local);
                var parts = new List<string>();
                if (sshCount > 0) parts.Add($"{sshCount} SSH");
                if (localCount > 0) parts.Add($"{localCount} local");
                var summary = parts.Count > 0 ? string.Join(", ", parts) : "No profiles";

                var searchTerms = new List<string> { link.Name };
                foreach (var profile in config.Profiles)
                {
                    if (!string.IsNullOrWhiteSpace(profile.Name))
                        searchTerms.Add(profile.Name);
                    if (profile.Mode == TerminalProfileMode.SSH && profile.Ssh != null)
                    {
                        if (!string.IsNullOrWhiteSpace(profile.Ssh.Host))
                            searchTerms.Add(profile.Ssh.Host);
                        if (!string.IsNullOrWhiteSpace(profile.Ssh.Username))
                            searchTerms.Add(profile.Ssh.Username);
                    }
                    if (profile.Mode == TerminalProfileMode.Local && profile.Local != null)
                    {
                        if (!string.IsNullOrWhiteSpace(profile.Local.StartupDirectory))
                            searchTerms.Add(profile.Local.StartupDirectory);
                        searchTerms.Add(profile.Local.Shell.ToString());
                    }
                }

                var searchIndex = string.Join(" ", searchTerms).ToLowerInvariant();

                // Workspace view item
                _workspaceItems.Add(new WorkspaceWidgetItem
                {
                    Link = link,
                    Display = link.Name,
                    Summary = summary,
                    SearchIndex = searchIndex
                });

                // Tree view item
                var profileItems = config.Profiles
                    .OrderBy(p => p.Order)
                    .Select(p => new ProfileTreeItem { Profile = p, ParentLink = link })
                    .ToList();

                _treeItems.Add(new WorkspaceTreeItem
                {
                    Link = link,
                    WorkspaceName = link.Name,
                    Summary = summary,
                    Profiles = new ObservableCollection<ProfileTreeItem>(profileItems),
                    SearchIndex = searchIndex
                });
            }

            ApplyFilter(SearchBox.Text);
            ApplyRestoredExpandedStates();
        }
        catch
        {
            // Ignore failures to load workspace items
        }
    }

    #region View Toggle

    private void ToggleView_Click(object sender, RoutedEventArgs e)
    {
        _isTreeView = !_isTreeView;
        if (_isTreeView)
        {
            WorkspaceList.Visibility = Visibility.Collapsed;
            TreeViewPanel.Visibility = Visibility.Visible;
            ToggleViewButton.Content = "▦";
            ToggleViewButton.ToolTip = "Switch to workspace view";
        }
        else
        {
            WorkspaceList.Visibility = Visibility.Visible;
            TreeViewPanel.Visibility = Visibility.Collapsed;
            ToggleViewButton.Content = "☰";
            ToggleViewButton.ToolTip = "Switch to tree view";
        }
        _ = SaveStateAsync();
    }

    #endregion

    #region Search / Filter

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (WorkspaceList == null || SearchBox == null) return;
        ApplyFilter(SearchBox.Text);
    }

    private void ApplyFilter(string? searchText)
    {
        var query = (searchText ?? string.Empty).Trim();
        if (string.Equals(query, SearchPlaceholderText, System.StringComparison.OrdinalIgnoreCase))
            query = string.Empty;

        query = query.ToLowerInvariant();

        // Filter workspace view
        if (string.IsNullOrWhiteSpace(query))
        {
            WorkspaceList.ItemsSource = _workspaceItems;
            TreeItemsControl.ItemsSource = _treeItems;
            // Collapse all when no search
            foreach (var item in _treeItems)
                item.IsExpanded = true;
        }
        else
        {
            // Workspace view: filter by workspace-level search index
            var filteredWorkspaces = _workspaceItems.Where(item => item.SearchIndex.Contains(query)).ToList();
            WorkspaceList.ItemsSource = new ObservableCollection<WorkspaceWidgetItem>(filteredWorkspaces);

            // Tree view: show workspaces that match at workspace or profile level,
            // and auto-expand those with matching profiles
            var filteredTree = new ObservableCollection<WorkspaceTreeItem>();
            foreach (var item in _treeItems)
            {
                bool workspaceMatches = item.WorkspaceName.ToLowerInvariant().Contains(query);
                bool anyProfileMatches = item.Profiles.Any(p =>
                    p.Name.ToLowerInvariant().Contains(query) ||
                    p.Detail.ToLowerInvariant().Contains(query));

                if (workspaceMatches || anyProfileMatches)
                {
                    // Auto-expand if a profile matches the search
                    item.IsExpanded = anyProfileMatches || workspaceMatches;
                    filteredTree.Add(item);
                }
            }
            TreeItemsControl.ItemsSource = filteredTree;
        }
    }

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (SearchBox.Text == SearchPlaceholderText)
        {
            SearchBox.Text = string.Empty;
            SearchBox.Foreground = System.Windows.Media.Brushes.White;
        }
    }

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            SearchBox.Text = SearchPlaceholderText;
            SearchBox.Foreground = System.Windows.Media.Brushes.LightGray;
        }
    }

    #endregion

    #region Workspace View Actions

    private void WorkspaceList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (WorkspaceList.SelectedItem is WorkspaceWidgetItem item)
            OpenWorkspace(item.Link);
    }

    #endregion

    #region Tree View Actions

    private void WorkspaceHeader_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement fe && fe.DataContext is WorkspaceTreeItem treeItem)
        {
            OpenWorkspace(treeItem.Link);
            e.Handled = true;
        }
    }

    private void OpenWorkspaceFromContext_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
        {
            var contextMenu = menuItem.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is FrameworkElement target &&
                target.DataContext is WorkspaceTreeItem treeItem)
            {
                OpenWorkspace(treeItem.Link);
            }
        }
    }

    private async void AddProfileFromContext_Click(object sender, RoutedEventArgs e)
    {
        WorkspaceTreeItem? treeItem = null;
        if (sender is MenuItem menuItem)
        {
            var contextMenu = menuItem.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is FrameworkElement target)
                treeItem = target.DataContext as WorkspaceTreeItem;
        }
        if (treeItem == null) return;

        await AddProfileToWorkspace(treeItem.Link);
    }

    private async void AddWorkspace_Click(object sender, RoutedEventArgs e)
    {
        await CreateNewWorkspace();
    }

    private void EditWorkspaceFromContext_Click(object sender, RoutedEventArgs e)
    {
        var treeItem = GetTreeItemFromContextMenu(sender);
        if (treeItem != null)
            OpenEditForm(treeItem.Link);
    }

    private async void DeleteWorkspaceFromContext_Click(object sender, RoutedEventArgs e)
    {
        var treeItem = GetTreeItemFromContextMenu(sender);
        if (treeItem != null)
            await DeleteWorkspace(treeItem.Link);
    }

    private void OpenWorkspaceItemFromContext_Click(object sender, RoutedEventArgs e)
    {
        var item = GetWorkspaceItemFromContextMenu(sender);
        if (item != null)
            OpenWorkspace(item.Link);
    }

    private async void AddProfileToWorkspaceItem_Click(object sender, RoutedEventArgs e)
    {
        var item = GetWorkspaceItemFromContextMenu(sender);
        if (item != null)
            await AddProfileToWorkspace(item.Link);
    }

    private void EditWorkspaceItem_Click(object sender, RoutedEventArgs e)
    {
        var item = GetWorkspaceItemFromContextMenu(sender);
        if (item != null)
            OpenEditForm(item.Link);
    }

    private async void DeleteWorkspaceItem_Click(object sender, RoutedEventArgs e)
    {
        var item = GetWorkspaceItemFromContextMenu(sender);
        if (item != null)
            await DeleteWorkspace(item.Link);
    }

    private static WorkspaceTreeItem? GetTreeItemFromContextMenu(object sender)
    {
        if (sender is MenuItem menuItem)
        {
            var contextMenu = menuItem.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is FrameworkElement target)
                return target.DataContext as WorkspaceTreeItem;
        }
        return null;
    }

    private static WorkspaceWidgetItem? GetWorkspaceItemFromContextMenu(object sender)
    {
        if (sender is MenuItem menuItem)
        {
            var contextMenu = menuItem.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is FrameworkElement target)
                return target.DataContext as WorkspaceWidgetItem;
        }
        return null;
    }

    private void ProfileItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement fe && fe.DataContext is ProfileTreeItem profileItem)
        {
            OpenSingleProfile(profileItem);
            e.Handled = true;
        }
    }

    private void OpenSingleProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem &&
            menuItem.DataContext is ProfileTreeItem profileItem)
        {
            OpenSingleProfile(profileItem);
        }
        else if (sender is FrameworkElement fe)
        {
            // Try to get from the context menu's placement target
            var contextMenu = fe as ContextMenu ?? (fe as MenuItem)?.Parent as ContextMenu;
            if (contextMenu?.PlacementTarget is FrameworkElement target &&
                target.DataContext is ProfileTreeItem item)
            {
                OpenSingleProfile(item);
            }
        }
    }

    private void OpenSingleProfile(ProfileTreeItem profileItem)
    {
        try
        {
            var config = TerminalsConfig.CreateDefault();
            config.Profiles.Add(profileItem.Profile);
            var window = new TerminalWorkspaceWindow(config, profileItem.ParentLink.Name);
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion

    #region Shared

    private void OpenWorkspace(Link link)
    {
        try
        {
            var config = TerminalsConfig.FromJson(link.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
            var window = new TerminalWorkspaceWindow(
                config, link.Name,
                persistProfiles: updated => _ = SaveWorkspaceProfilesAsync(link, updated));
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal workspace:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task CreateNewWorkspace()
    {
        try
        {
            var linkService = ((App?)App.Current)?.Services?.GetService<ILinkService>();
            if (linkService == null) return;

            // Create a new Terminals link with a default config
            var config = TerminalsConfig.CreateDefault();
            config.Profiles.Add(new TerminalProfile
            {
                Name = "Default",
                Mode = TerminalProfileMode.Local,
                Order = 0,
                Local = new LocalProfileConfig { Shell = LocalShell.PowerShell }
            });

            var newLink = new Link
            {
                Name = "New Terminal Workspace",
                Type = LinkType.Terminals,
                TerminalsConfigJson = config.ToJson(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            await linkService.CreateLinkAsync(newLink);
            RefreshWorkspaces();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to create workspace:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task AddProfileToWorkspace(Link workspaceLink)
    {
        try
        {
            var linkService = ((App?)App.Current)?.Services?.GetService<ILinkService>();
            if (linkService == null) return;

            var config = TerminalsConfig.FromJson(workspaceLink.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
            var nextOrder = config.Profiles.Count > 0 ? config.Profiles.Max(p => p.Order) + 1 : 0;

            config.Profiles.Add(new TerminalProfile
            {
                Name = $"Profile {config.Profiles.Count + 1}",
                Mode = TerminalProfileMode.Local,
                Order = nextOrder,
                Local = new LocalProfileConfig { Shell = LocalShell.PowerShell }
            });

            workspaceLink.TerminalsConfigJson = config.ToJson();
            workspaceLink.UpdatedAt = DateTime.UtcNow;
            await linkService.UpdateLinkAsync(workspaceLink);
            RefreshWorkspaces();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to add profile:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Saves tab renames and reordering made inside an open workspace window.</summary>
    private async Task SaveWorkspaceProfilesAsync(Link workspaceLink, TerminalsConfig config)
    {
        try
        {
            var linkService = ((App?)App.Current)?.Services?.GetService<ILinkService>();
            if (linkService == null) return;

            workspaceLink.TerminalsConfigJson = config.ToJson();
            workspaceLink.UpdatedAt = DateTime.UtcNow;
            await linkService.UpdateLinkAsync(workspaceLink);
            RefreshWorkspaces();
        }
        catch (Exception ex)
        {
            WinWork.UI.Utils.FileLogger.Log($"Failed to save terminal workspace profiles: {ex.Message}");
        }
    }

    private void OpenEditForm(Link link)
    {
        try
        {
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow?.ViewModel is MainWindowViewModel vm)
            {
                mainWindow.Show();
                mainWindow.Activate();
                _ = vm.ShowLinkDialog(linkToEdit: link);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open edit form:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task DeleteWorkspace(Link link)
    {
        var result = MessageBox.Show(
            $"Are you sure you want to delete \"{link.Name}\"?\nThis cannot be undone.",
            "Delete Workspace",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        try
        {
            var linkService = ((App?)App.Current)?.Services?.GetService<ILinkService>();
            if (linkService == null) return;

            await linkService.DeleteLinkAsync(link.Id);
            RefreshWorkspaces();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to delete workspace:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PositionWindow()
    {
        var screenWidth = SystemParameters.PrimaryScreenWidth;
        var screenHeight = SystemParameters.PrimaryScreenHeight;
        const int margin = 16;
        Left = screenWidth - Width - margin;
        Top = margin;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _ = SaveStateAsync();
        Hide();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        // Debounce: save position after drag ends (deferred)
        _positionSaveTimer?.Stop();
        _positionSaveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _positionSaveTimer.Tick += (s, args) =>
        {
            _positionSaveTimer.Stop();
            _ = SaveStateAsync();
        };
        _positionSaveTimer.Start();
    }

    private System.Windows.Threading.DispatcherTimer? _positionSaveTimer;

    #endregion

    #region State Persistence

    private ISettingsService? GetSettingsService()
        => ((App?)App.Current)?.Services?.GetService<ISettingsService>();

    private async Task SaveStateAsync()
    {
        try
        {
            var svc = GetSettingsService();
            if (svc == null) return;

            await svc.SetSettingAsync("TerminalWidget.Left", Left.ToString());
            await svc.SetSettingAsync("TerminalWidget.Top", Top.ToString());
            await svc.SetSettingAsync("TerminalWidget.IsTreeView", _isTreeView.ToString());

            // Save expanded workspace IDs
            var expandedIds = _treeItems
                .Where(t => t.IsExpanded)
                .Select(t => t.Link.Id.ToString());
            await svc.SetSettingAsync("TerminalWidget.ExpandedIds", string.Join(",", expandedIds));
        }
        catch { }
    }

    private async Task RestoreStateAsync()
    {
        try
        {
            var svc = GetSettingsService();
            if (svc == null)
            {
                PositionWindow();
                return;
            }

            // Restore position
            var leftStr = await svc.GetSettingAsync("TerminalWidget.Left");
            var topStr = await svc.GetSettingAsync("TerminalWidget.Top");

            if (double.TryParse(leftStr, out var left) && double.TryParse(topStr, out var top))
            {
                // Validate on-screen
                var screenWidth = SystemParameters.PrimaryScreenWidth;
                var screenHeight = SystemParameters.PrimaryScreenHeight;
                if (left >= 0 && left < screenWidth - 50 && top >= 0 && top < screenHeight - 50)
                {
                    Left = left;
                    Top = top;
                }
                else
                {
                    PositionWindow();
                }
            }
            else
            {
                PositionWindow();
            }

            // Restore view mode
            var isTreeStr = await svc.GetSettingAsync("TerminalWidget.IsTreeView");
            if (bool.TryParse(isTreeStr, out var isTree) && isTree)
            {
                _isTreeView = true;
                WorkspaceList.Visibility = Visibility.Collapsed;
                TreeViewPanel.Visibility = Visibility.Visible;
                ToggleViewButton.Content = "▦";
                ToggleViewButton.ToolTip = "Switch to workspace view";
            }

            // Restore expanded states (applied after RefreshWorkspaces populates _treeItems)
            var expandedStr = await svc.GetSettingAsync("TerminalWidget.ExpandedIds");
            if (!string.IsNullOrWhiteSpace(expandedStr))
            {
                _restoredExpandedIds = expandedStr.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => int.TryParse(s, out var id) ? id : -1)
                    .Where(id => id >= 0)
                    .ToHashSet();
            }
        }
        catch
        {
            PositionWindow();
        }
    }

    private HashSet<int>? _restoredExpandedIds;

    /// <summary>
    /// Called after RefreshWorkspaces populates tree items to restore expanded states.
    /// </summary>
    private void ApplyRestoredExpandedStates()
    {
        if (_restoredExpandedIds == null || _restoredExpandedIds.Count == 0) return;

        foreach (var item in _treeItems)
        {
            item.IsExpanded = _restoredExpandedIds.Contains(item.Link.Id);
        }
        _restoredExpandedIds = null; // Only apply once
    }

    #endregion
}
