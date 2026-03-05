using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.Views.Apps;

/// <summary>
/// Dialog for creating/editing connections between app steps
/// </summary>
public partial class ConnectionEditorDialog : Window
{
    private readonly IComponentTypeService _componentTypeService;
    private readonly AppStep _fromStep;
    private readonly AppStep _toStep;

    public StepConnection? ConnectionResult { get; private set; }

    public ConnectionEditorDialog(
        IComponentTypeService componentTypeService,
        AppStep fromStep,
        AppStep toStep,
        StepConnection? existingConnection = null)
    {
        InitializeComponent();
        ApplyConsistentStyling();
        
        _componentTypeService = componentTypeService;
        _fromStep = fromStep;
        _toStep = toStep;

        // Load component info
        LoadConnectionInfo(existingConnection);
    }

    private async void LoadConnectionInfo(StepConnection? existingConnection)
    {
        try
        {
            var fromComponent = await _componentTypeService.GetComponentTypeAsync(_fromStep.ComponentTypeId);
            var toComponent = await _componentTypeService.GetComponentTypeAsync(_toStep.ComponentTypeId);

            FromStepText.Text = $"{fromComponent.Icon} {_fromStep.StepName}";
            ToStepText.Text = $"{toComponent.Icon} {_toStep.StepName}";

            if (existingConnection != null)
            {
                FromOutputTextBox.Text = existingConnection.FromOutput;
                ToInputTextBox.Text = existingConnection.ToInput;
                ConditionTextBox.Text = existingConnection.Condition ?? string.Empty;
            }
        }
        catch
        {
            FromStepText.Text = _fromStep.StepName;
            ToStepText.Text = _toStep.StepName;
        }
    }

    private void OK_Click(object sender, RoutedEventArgs e)
    {
        // Validate
        if (string.IsNullOrWhiteSpace(FromOutputTextBox.Text))
        {
            MessageBox.Show("From Output variable name is required.", 
                "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            FromOutputTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(ToInputTextBox.Text))
        {
            MessageBox.Show("To Input variable name is required.", 
                "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            ToInputTextBox.Focus();
            return;
        }

        ConnectionResult = new StepConnection
        {
            FromStepId = _fromStep.Id,
            ToStepId = _toStep.Id,
            FromOutput = FromOutputTextBox.Text.Trim(),
            ToInput = ToInputTextBox.Text.Trim(),
            Condition = string.IsNullOrWhiteSpace(ConditionTextBox.Text) ? null : ConditionTextBox.Text.Trim()
        };

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        var help = @"Connection Configuration Help:

From Output: The variable name from the source component's output
  Example: StatusCode, Body, ConditionMet

To Input: The variable name for the target component's input
  Example: url, message, variableName

Condition (Optional): Expression to evaluate before passing data
  Format: {variableName} operator value
  Examples:
    - {StatusCode} == 200
    - {ConditionMet} == true
    - {count} > 5

If condition is specified, data only flows when condition is true.";

        MessageBox.Show(help, "Help", MessageBoxButton.OK, MessageBoxImage.Information);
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
