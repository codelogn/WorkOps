using System.Windows;
using System.Windows.Input;
using WinWork.Models;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.UI.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.Views.Apps;

public partial class TriggerEditorDialog : Window
{
    private readonly AppTrigger? _existingTrigger;
    private readonly ICronSchedulerService _cronScheduler;
    public AppTrigger? Trigger { get; private set; }

    public TriggerEditorDialog(AppTrigger? trigger, int appId)
    {
        InitializeComponent();
        ApplyConsistentStyling();
        _existingTrigger = trigger;
        
        var services = (App.Current as App)?.Services;
        if (services == null)
            throw new InvalidOperationException("Service provider not available");

        using var scope = services.CreateScope();
        _cronScheduler = scope.ServiceProvider.GetRequiredService<ICronSchedulerService>();

        if (trigger != null)
        {
            Title = "Edit Trigger";
            LoadTrigger(trigger);
        }
        else
        {
            Title = "Add Trigger";
            Trigger = new AppTrigger { AppId = appId };
            TriggerTypeComboBox.SelectedIndex = 0; // Default to Cron
        }
    }

    private void LoadTrigger(AppTrigger trigger)
    {
        // Select trigger type
        for (int i = 0; i < TriggerTypeComboBox.Items.Count; i++)
        {
            if (TriggerTypeComboBox.Items[i] is System.Windows.Controls.ComboBoxItem item && 
                item.Tag?.ToString() == trigger.TriggerType)
            {
                TriggerTypeComboBox.SelectedIndex = i;
                break;
            }
        }

        CronExpressionTextBox.Text = trigger.CronExpression;
        HotkeyTextBox.Text = trigger.HotkeyCombo;
        IsEnabledCheckBox.IsChecked = trigger.IsEnabled;
    }

    private void TriggerTypeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (TriggerTypeComboBox.SelectedItem is not System.Windows.Controls.ComboBoxItem selectedItem) return;

        var triggerType = selectedItem.Tag?.ToString();

        // Show/hide panels based on type
        CronPanel.Visibility = triggerType == "Cron" ? Visibility.Visible : Visibility.Collapsed;
        HotkeyPanel.Visibility = triggerType == "Hotkey" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OK_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateInput())
            return;

        var selectedItem = TriggerTypeComboBox.SelectedItem as System.Windows.Controls.ComboBoxItem;
        var triggerType = selectedItem?.Tag?.ToString() ?? "Cron";

        if (_existingTrigger != null)
        {
            // Update existing
            _existingTrigger.TriggerType = triggerType;
            _existingTrigger.CronExpression = triggerType == "Cron" ? CronExpressionTextBox.Text : null;
            _existingTrigger.HotkeyCombo = triggerType == "Hotkey" ? HotkeyTextBox.Text : null;
            _existingTrigger.IsEnabled = IsEnabledCheckBox.IsChecked ?? true;
            Trigger = _existingTrigger;
        }
        else
        {
            // Create new
            Trigger!.TriggerType = triggerType;
            Trigger.CronExpression = triggerType == "Cron" ? CronExpressionTextBox.Text : null;
            Trigger.HotkeyCombo = triggerType == "Hotkey" ? HotkeyTextBox.Text : null;
            Trigger.IsEnabled = IsEnabledCheckBox.IsChecked ?? true;
        }

        DialogResult = true;
        Close();
    }

    private bool ValidateInput()
    {
        var selectedItem = TriggerTypeComboBox.SelectedItem as System.Windows.Controls.ComboBoxItem;
        var triggerType = selectedItem?.Tag?.ToString();

        if (string.IsNullOrEmpty(triggerType))
        {
            MessageBox.Show("Please select a trigger type.", "Validation Error", 
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (triggerType == "Cron")
        {
            if (string.IsNullOrWhiteSpace(CronExpressionTextBox.Text))
            {
                MessageBox.Show("Please enter a cron expression.", "Validation Error", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!_cronScheduler.IsValidCronExpression(CronExpressionTextBox.Text))
            {
                MessageBox.Show("Invalid cron expression format.\nExpected format: minute hour day month dayOfWeek\nExample: 0 9 * * * (daily at 9am)", 
                    "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        if (triggerType == "Hotkey")
        {
            if (string.IsNullOrWhiteSpace(HotkeyTextBox.Text))
            {
                MessageBox.Show("Please enter a hotkey combination.", "Validation Error", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        return true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) return;
        this.DragMove();
    }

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
