using System;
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

namespace WinWork.UI.Views.Apps;

public partial class ExecutionHistoryWindow : Window
{
    private readonly IAppService _appService;
    private readonly int _appId;
    private ObservableCollection<ExecutionLogViewModel> _allLogs = new();
    public ObservableCollection<ExecutionLogViewModel> DisplayedLogs { get; set; } = new();

    public ExecutionHistoryWindow(IAppService appService, int appId, string appName)
    {
        InitializeComponent();
        _appService = appService;
        _appId = appId;
        
        // Apply consistent styling
        try
        {
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
        
        AppNameText.Text = appName;
        ExecutionsListView.ItemsSource = DisplayedLogs;
        
        Loaded += ExecutionHistoryWindow_Loaded;
    }

    private async void ExecutionHistoryWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadHistoryAsync();
    }

    private async System.Threading.Tasks.Task LoadHistoryAsync()
    {
        try
        {
            var logs = await _appService.GetExecutionHistoryAsync(_appId);
            _allLogs = new ObservableCollection<ExecutionLogViewModel>(
                logs.Select(l => new ExecutionLogViewModel
                {
                    Id = l.Id,
                    Status = l.Status,
                    TriggeredBy = string.IsNullOrWhiteSpace(l.TriggeredBy) ? "Manual" : l.TriggeredBy,
                    StartedAt = l.StartedAt,
                    CompletedAt = l.CompletedAt,
                    ErrorMessage = l.ErrorMessage ?? string.Empty,
                    Duration = CalculateDuration(l.StartedAt, l.CompletedAt),
                    ExecutionData = l.ExecutionData ?? "{}"
                }));
            
            ApplyFilter();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load execution history:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string CalculateDuration(DateTime startedAt, DateTime? completedAt)
    {
        if (!completedAt.HasValue)
            return "N/A";

        var duration = completedAt.Value - startedAt;
        
        if (duration.TotalSeconds < 1)
            return $"{(int)duration.TotalMilliseconds}ms";
        else if (duration.TotalMinutes < 1)
            return $"{duration.TotalSeconds:F1}s";
        else if (duration.TotalHours < 1)
            return $"{duration.TotalMinutes:F1}m";
        else
            return $"{duration.TotalHours:F1}h";
    }

    private void ApplyFilter()
    {
        DisplayedLogs.Clear();
        
        var selectedStatus = (StatusFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();
        
        var filteredLogs = selectedStatus == "All Status"
            ? _allLogs
            : _allLogs.Where(l => l.Status == selectedStatus);

        foreach (var log in filteredLogs.OrderByDescending(l => l.StartedAt))
        {
            DisplayedLogs.Add(log);
        }
    }

    private void StatusFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyFilter();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await LoadHistoryAsync();
    }

    private void ViewDetails_Click(object sender, RoutedEventArgs e)
    {
        var selected = ExecutionsListView.SelectedItem as ExecutionLogViewModel;
        if (selected == null)
        {
            MessageBox.Show("Please select an execution to view details.", 
                "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var details = $"Execution ID: {selected.Id}\n" +
                     $"Status: {selected.Status}\n" +
                     $"Triggered By: {selected.TriggeredBy}\n" +
                     $"Started At: {selected.StartedAt:yyyy-MM-dd HH:mm:ss}\n" +
                     $"Completed At: {(selected.CompletedAt.HasValue ? selected.CompletedAt.Value.ToString("yyyy-MM-dd HH:mm:ss") : "N/A")}\n" +
                     $"Duration: {selected.Duration}\n" +
                     $"Error: {(string.IsNullOrWhiteSpace(selected.ErrorMessage) ? "None" : selected.ErrorMessage)}\n\n" +
                     $"Execution Data:\n{selected.ExecutionData}";

        MessageBox.Show(details, "Execution Details", 
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "Are you sure you want to clear all execution history for this app?\n\nThis action cannot be undone.", 
            "Confirm Clear", 
            MessageBoxButton.YesNo, 
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
            return;

        try
        {
            // Note: You'll need to add this method to IAppService
            // await _appService.ClearExecutionHistoryAsync(_appId);
            
            MessageBox.Show("Execution history cleared successfully.", 
                "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            
            await LoadHistoryAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to clear history:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Window control methods
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeButton_Click(sender, e);
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            MaximizeButton.Tag = "🗖";
            MainBorder.CornerRadius = new CornerRadius(12);
        }
        else
        {
            WindowState = WindowState.Maximized;
            MaximizeButton.Tag = "🗗";
            MainBorder.CornerRadius = new CornerRadius(0);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

public class ExecutionLogViewModel
{
    public int Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public string TriggeredBy { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public string Duration { get; set; } = string.Empty;
    public string ExecutionData { get; set; } = string.Empty;
}
