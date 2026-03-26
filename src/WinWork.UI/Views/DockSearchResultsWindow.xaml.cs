using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>
/// Dedicated search results window that appears adjacent to the edge dock.
/// </summary>
public partial class DockSearchResultsWindow : Window
{
    /// <summary>
    /// Raised when a search result is selected and should be opened.
    /// </summary>
    public event Action<SearchResultItemViewModel>? ResultOpened;

    public DockSearchResultsWindow()
    {
        InitializeComponent();
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }

    /// <summary>
    /// Position the window right next to the edge dock panel.
    /// </summary>
    public void PositionNextToDock(double dockRight, double dockTop, double dockHeight)
    {
        Left = dockRight; // no gap — flush with dock to prevent mouse-leave issues
        Top = dockTop + (dockHeight - Height) / 2; // vertically centered relative to dock

        // Clamp to screen bounds
        var workArea = SystemParameters.WorkArea;
        if (Top + Height > workArea.Bottom)
            Top = workArea.Bottom - Height;
        if (Top < workArea.Top)
            Top = workArea.Top;
        if (Left + Width > workArea.Right)
            Left = workArea.Right - Width;
    }

    /// <summary>
    /// Show the loading state.
    /// </summary>
    public void ShowLoading(string query)
    {
        SearchHeaderText.Text = $"Results for \"{query}\"";
        SearchLoadingText.Visibility = Visibility.Visible;
        SearchNoResults.Visibility = Visibility.Collapsed;
        SearchResultsList.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Display search results.
    /// </summary>
    public void ShowResults(List<SearchResultItemViewModel> results, string query)
    {
        var actionableCount = results.Count(result => result.IsActionable);
        SearchHeaderText.Text = $"Results for \"{query}\" ({actionableCount})";
        SearchLoadingText.Visibility = Visibility.Collapsed;

        if (actionableCount == 0)
        {
            SearchNoResults.Visibility = Visibility.Visible;
            SearchResultsList.Visibility = Visibility.Collapsed;
        }
        else
        {
            SearchNoResults.Visibility = Visibility.Collapsed;
            SearchResultsList.ItemsSource = results;
            SearchResultsList.Visibility = Visibility.Visible;
            SearchResultsList.SelectedItem = results.FirstOrDefault(result => result.IsActionable);
        }
    }

    /// <summary>
    /// Show no-results state (e.g., on error).
    /// </summary>
    public void ShowNoResults()
    {
        SearchLoadingText.Visibility = Visibility.Collapsed;
        SearchNoResults.Visibility = Visibility.Visible;
        SearchResultsList.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Navigate selection up.
    /// </summary>
    public void SelectPrevious()
    {
        if (SearchResultsList.Items.Count > 0 && SearchResultsList.SelectedIndex > 0)
        {
            var nextIndex = SearchResultsList.SelectedIndex - 1;
            while (nextIndex >= 0 && SearchResultsList.Items[nextIndex] is SearchResultItemViewModel item && !item.IsActionable)
            {
                nextIndex--;
            }

            if (nextIndex < 0)
            {
                return;
            }

            SearchResultsList.SelectedIndex = nextIndex;
            SearchResultsList.ScrollIntoView(SearchResultsList.SelectedItem);
        }
    }

    /// <summary>
    /// Navigate selection down.
    /// </summary>
    public void SelectNext()
    {
        if (SearchResultsList.Items.Count > 0 && SearchResultsList.SelectedIndex < SearchResultsList.Items.Count - 1)
        {
            var nextIndex = SearchResultsList.SelectedIndex + 1;
            while (nextIndex < SearchResultsList.Items.Count && SearchResultsList.Items[nextIndex] is SearchResultItemViewModel item && !item.IsActionable)
            {
                nextIndex++;
            }

            if (nextIndex >= SearchResultsList.Items.Count)
            {
                return;
            }

            SearchResultsList.SelectedIndex = nextIndex;
            SearchResultsList.ScrollIntoView(SearchResultsList.SelectedItem);
        }
    }

    /// <summary>
    /// Open the currently selected result.
    /// </summary>
    public void OpenSelected()
    {
        if (SearchResultsList.SelectedItem is SearchResultItemViewModel result && result.IsActionable)
        {
            ResultOpened?.Invoke(result);
        }
    }

    private void SearchResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelected();
    }

    private void SearchResultsList_KeyDown(object sender, KeyEventArgs e)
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

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        // Don't auto-hide — let the edge dock manage visibility
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Just hide, don't actually close
        e.Cancel = true;
        Hide();
    }
}
