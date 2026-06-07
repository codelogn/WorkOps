using System.Collections.Generic;
using System.Collections.ObjectModel;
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

public partial class TerminalWorkspaceWidgetWindow : Window
{
    private const string SearchPlaceholderText = "Search server or workspace...";
    private readonly ObservableCollection<WorkspaceWidgetItem> _workspaceItems = new();

    public TerminalWorkspaceWidgetWindow()
    {
        InitializeComponent();
        WinWork.UI.Utils.WindowTracking.Track(this, "TerminalWidget");
        WorkspaceList.ItemsSource = _workspaceItems;
        SearchBox.Text = SearchPlaceholderText;
        SearchBox.Foreground = System.Windows.Media.Brushes.LightGray;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionWindow();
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
            {
                return;
            }

            var allLinks = await linkService.GetAllLinksAsync();
            var terminalsLinks = allLinks.Where(l => l.Type == LinkType.Terminals).ToList();

            _workspaceItems.Clear();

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

                _workspaceItems.Add(new WorkspaceWidgetItem
                {
                    Link = link,
                    Display = link.Name,
                    Summary = summary,
                    SearchIndex = string.Join(" ", searchTerms).ToLowerInvariant()
                });
            }

            ApplyWorkspaceFilter(SearchBox.Text);
        }
        catch
        {
            // Ignore failures to load workspace items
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

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // TextChanged can fire while InitializeComponent() is still building the visual tree
        // (the SearchBox is parsed before WorkspaceList), so the named fields aren't assigned yet.
        // Bail out until the window is fully constructed to avoid a NullReferenceException that
        // would throw out of the constructor and prevent the widget from ever showing.
        if (WorkspaceList == null || SearchBox == null) return;
        ApplyWorkspaceFilter(SearchBox.Text);
    }

    private void ApplyWorkspaceFilter(string? searchText)
    {
        var query = (searchText ?? string.Empty).Trim();
        if (string.Equals(query, SearchPlaceholderText, System.StringComparison.OrdinalIgnoreCase))
        {
            query = string.Empty;
        }

        query = query.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(query))
        {
            WorkspaceList.ItemsSource = _workspaceItems;
            return;
        }

        var filtered = _workspaceItems.Where(item => item.SearchIndex.Contains(query)).ToList();
        WorkspaceList.ItemsSource = new ObservableCollection<WorkspaceWidgetItem>(filtered);
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        OpenSelectedWorkspace();
    }

    private void WorkspaceList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelectedWorkspace();
    }

    private void OpenSelectedWorkspace()
    {
        if (WorkspaceList.SelectedItem is not WorkspaceWidgetItem item)
            return;

        try
        {
            var config = TerminalsConfig.FromJson(item.Link.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
            var profiles = config.Profiles.OrderBy(p => p.Order).Take(Math.Max(1, config.MaxAutoOpenTabs)).ToList();
            WinWork.Core.Services.ExternalTerminalLauncher.LaunchWorkspace(profiles, null);
            // Hide (not Close) so the singleton widget stays alive and the control-bar /
            // settings toggle can re-show it. Close() would destroy the window, leaving a
            // dangling reference that makes the Terminal toggle silently fail.
            Hide();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal workspace:\n{ex.Message}", "WinWork Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }
}
