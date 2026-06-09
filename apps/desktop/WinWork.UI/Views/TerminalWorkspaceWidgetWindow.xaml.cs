using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;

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

    public TerminalWorkspaceWidgetWindow()
    {
        InitializeComponent();
        WinWork.UI.Utils.WindowTracking.Track(this, "TerminalWidget");
        WorkspaceList.ItemsSource = _workspaceItems;
        TreeItemsControl.ItemsSource = _treeItems;
        SearchBox.Text = SearchPlaceholderText;
        SearchBox.Foreground = System.Windows.Media.Brushes.LightGray;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionWindow();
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
            var profiles = new List<TerminalProfile> { profileItem.Profile };
            ExternalTerminalLauncher.LaunchWorkspace(profiles, null);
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
            var profiles = config.Profiles.OrderBy(p => p.Order).Take(Math.Max(1, config.MaxAutoOpenTabs)).ToList();
            ExternalTerminalLauncher.LaunchWorkspace(profiles, null);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal workspace:\n{ex.Message}", "WinWork Terminal",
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
        Hide();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    #endregion
}
