using System;
using System.Windows;
using AppModel = WinWork.Models.App;

namespace WinWork.UI.Views.Apps;

public partial class AppEditorDialog : Window
{
    private readonly AppModel? _existingApp;

    public AppModel AppResult { get; private set; } = null!;

    public AppEditorDialog(AppModel? existingApp = null)
    {
        _existingApp = existingApp;
        InitializeComponent();
        
        if (_existingApp != null)
        {
            Title = "Edit App";
            NameTextBox.Text = _existingApp.Name;
            DescriptionTextBox.Text = _existingApp.Description;
            IconTextBox.Text = _existingApp.Icon;
            ShowInMenuCheckBox.IsChecked = _existingApp.ShowInMenu;
            RunAsServiceCheckBox.IsChecked = _existingApp.RunAsService;
            IsActiveCheckBox.IsChecked = _existingApp.IsActive;
        }
        else
        {
            Title = "New App";
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Validation
        if (string.IsNullOrWhiteSpace(NameTextBox.Text))
        {
            MessageBox.Show("Please enter an app name.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            NameTextBox.Focus();
            return;
        }

        // Create or update app
        if (_existingApp != null)
        {
            // Update existing
            AppResult = _existingApp;
            AppResult.Name = NameTextBox.Text.Trim();
            AppResult.Description = DescriptionTextBox.Text.Trim();
            AppResult.Icon = IconTextBox.Text.Trim();
            AppResult.ShowInMenu = ShowInMenuCheckBox.IsChecked ?? true;
            AppResult.RunAsService = RunAsServiceCheckBox.IsChecked ?? false;
            AppResult.IsActive = IsActiveCheckBox.IsChecked ?? true;
        }
        else
        {
            // Create new
            AppResult = new AppModel
            {
                Name = NameTextBox.Text.Trim(),
                Description = DescriptionTextBox.Text.Trim(),
                Icon = IconTextBox.Text.Trim(),
                ShowInMenu = ShowInMenuCheckBox.IsChecked ?? true,
                RunAsService = RunAsServiceCheckBox.IsChecked ?? false,
                IsActive = IsActiveCheckBox.IsChecked ?? true
            };
        }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
