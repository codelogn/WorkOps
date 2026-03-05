using System.Windows;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.Views.Apps;

public partial class TriggersWindow : Window
{
    private readonly IAppTriggerService _triggerService;
    private readonly ICronSchedulerService _cronScheduler;
    private readonly int _appId;
    private readonly string _appName;

    public TriggersWindow(int appId, string appName)
    {
        InitializeComponent();
        ApplyConsistentStyling();
        _appId = appId;
        _appName = appName;
        
        var services = (App.Current as App)?.Services;
        if (services == null)
            throw new InvalidOperationException("Service provider not available");

        using var scope = services.CreateScope();
        _triggerService = scope.ServiceProvider.GetRequiredService<IAppTriggerService>();
        _cronScheduler = scope.ServiceProvider.GetRequiredService<ICronSchedulerService>();
        
        AppNameText.Text = $"App: {_appName}";
        
        Loaded += async (s, e) => await LoadTriggersAsync();
    }

    private async Task LoadTriggersAsync()
    {
        try
        {
            var triggers = await _triggerService.GetTriggersAsync(_appId);
            TriggersDataGrid.ItemsSource = triggers;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load triggers: {ex.Message}", "Error", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TriggersDataGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var hasSelection = TriggersDataGrid.SelectedItem != null;
        EditButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection;
        ToggleButton.IsEnabled = hasSelection;
    }

    private void TriggersDataGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (TriggersDataGrid.SelectedItem != null)
        {
            EditTrigger_Click(sender, e);
        }
    }

    private async void AddTrigger_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new TriggerEditorDialog(null, _appId);
        if (dialog.ShowDialog() == true && dialog.Trigger != null)
        {
            try
            {
                var created = await _triggerService.CreateTriggerAsync(dialog.Trigger);
                
                // Schedule if it's a cron trigger
                if (created.TriggerType == "Cron" && created.IsEnabled && !string.IsNullOrEmpty(created.CronExpression))
                {
                    _cronScheduler.ScheduleApp(created.Id, created.AppId, created.CronExpression);
                }
                
                await LoadTriggersAsync();
                MessageBox.Show("Trigger created successfully!", "Success", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to create trigger: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void EditTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (TriggersDataGrid.SelectedItem is not AppTrigger trigger) return;

        var dialog = new TriggerEditorDialog(trigger, _appId);
        if (dialog.ShowDialog() == true && dialog.Trigger != null)
        {
            try
            {
                // Unschedule old cron trigger
                if (trigger.TriggerType == "Cron")
                {
                    _cronScheduler.UnscheduleApp(trigger.Id);
                }
                
                await _triggerService.UpdateTriggerAsync(dialog.Trigger);
                
                // Reschedule if it's a cron trigger
                if (dialog.Trigger.TriggerType == "Cron" && dialog.Trigger.IsEnabled && 
                    !string.IsNullOrEmpty(dialog.Trigger.CronExpression))
                {
                    _cronScheduler.ScheduleApp(dialog.Trigger.Id, dialog.Trigger.AppId, dialog.Trigger.CronExpression);
                }
                
                await LoadTriggersAsync();
                MessageBox.Show("Trigger updated successfully!", "Success", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to update trigger: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void DeleteTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (TriggersDataGrid.SelectedItem is not AppTrigger trigger) return;

        var result = MessageBox.Show(
            $"Are you sure you want to delete this trigger?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            try
            {
                // Unschedule if it's a cron trigger
                if (trigger.TriggerType == "Cron")
                {
                    _cronScheduler.UnscheduleApp(trigger.Id);
                }
                
                await _triggerService.DeleteTriggerAsync(trigger.Id);
                await LoadTriggersAsync();
                
                MessageBox.Show("Trigger deleted successfully!", "Success", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to delete trigger: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void ToggleEnable_Click(object sender, RoutedEventArgs e)
    {
        if (TriggersDataGrid.SelectedItem is not AppTrigger trigger) return;

        try
        {
            var newState = !trigger.IsEnabled;
            await _triggerService.EnableTriggerAsync(trigger.Id, newState);
            
            // Schedule/unschedule cron trigger
            if (trigger.TriggerType == "Cron" && !string.IsNullOrEmpty(trigger.CronExpression))
            {
                if (newState)
                {
                    _cronScheduler.ScheduleApp(trigger.Id, trigger.AppId, trigger.CronExpression);
                }
                else
                {
                    _cronScheduler.UnscheduleApp(trigger.Id);
                }
            }
            
            await LoadTriggersAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to toggle trigger: {ex.Message}", "Error", 
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) return;
        this.DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ApplyConsistentStyling()
    {
        try
        {
            WindowStylingHelper.ApplyModernChrome(this);
            var settingsService = (App.Current as App)?.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }
}
