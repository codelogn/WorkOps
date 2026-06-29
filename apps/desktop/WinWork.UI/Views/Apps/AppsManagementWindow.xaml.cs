using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.UI.Services;
using WinWork.UI.Utils;
using AppModel = WinWork.Models.App;

namespace WinWork.UI.Views.Apps;

public partial class AppsManagementWindow : Window, INotifyPropertyChanged
{
    private readonly IAppService _appService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDataChangeNotifier? _changeNotifier;
    private AppModel? _selectedApp;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<AppModel> Apps { get; set; } = new();

    public bool HasSelectedApp => _selectedApp != null;

    public AppsManagementWindow(IAppService appService, IServiceProvider serviceProvider)
    {
        _appService = appService;
        _serviceProvider = serviceProvider;
        InitializeComponent();
        WindowTracking.Track(this, "AppsManagement");
        DataContext = this;

        // Apply consistent styling
        try
        {
            var settingsService = serviceProvider.GetService(typeof(ISettingsService)) as ISettingsService;
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }

        _changeNotifier = serviceProvider.GetService(typeof(IDataChangeNotifier)) as IDataChangeNotifier;
        if (_changeNotifier != null)
            _changeNotifier.AppChanged += OnAppChanged;

        LoadApps();
    }

    private void OnAppChanged(object? sender, AppChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(LoadApps));
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_changeNotifier != null)
            _changeNotifier.AppChanged -= OnAppChanged;
        base.OnClosed(e);
    }

    private async void LoadApps()
    {
        try
        {
            var apps = await _appService.GetAllAppsAsync();
            Apps.Clear();
            foreach (var app in apps)
            {
                Apps.Add(app);
            }
            AppsListView.ItemsSource = Apps;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to load apps: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AppsListView_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _selectedApp = AppsListView.SelectedItem as AppModel;
        OnPropertyChanged(nameof(HasSelectedApp));
    }

    private async void NewApp_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AppEditorDialog(null);
        if (dialog.ShowDialog() == true && dialog.AppResult != null)
        {
            try
            {
                await _appService.CreateAppAsync(dialog.AppResult);
                LoadApps();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to create app: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void EditApp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;

        var dialog = new AppEditorDialog(_selectedApp);
        if (dialog.ShowDialog() == true && dialog.AppResult != null)
        {
            try
            {
                await _appService.UpdateAppAsync(dialog.AppResult);
                LoadApps();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to update app: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void DeleteApp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;

        var result = MessageBox.Show(
            $"Are you sure you want to delete '{_selectedApp.Name}'?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            try
            {
                await _appService.DeleteAppAsync(_selectedApp.Id);
                LoadApps();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to delete app: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private async void RunApp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;

        try
        {
            var result = await _appService.ExecuteAppAsync(_selectedApp.Id);
            
            if (result.Success)
            {
                MessageBox.Show(
                    $"App '{_selectedApp.Name}' executed successfully!",
                    "Success",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(
                    $"App execution failed:\n{result.ErrorMessage}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to run app: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DesignApp_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;
        
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var appStepService = scope.ServiceProvider.GetRequiredService<IAppStepService>();
            var componentTypeService = scope.ServiceProvider.GetRequiredService<IComponentTypeService>();
            var componentInstanceService = scope.ServiceProvider.GetRequiredService<IComponentInstanceService>();
            var contextFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<WinWorkDbContext>>();
            var workflowExecutor = scope.ServiceProvider.GetRequiredService<IWorkflowExecutor>();
            
            var designerWindow = new AppDesignerWindow(
                _appService, 
                componentTypeService,
                componentInstanceService,
                appStepService,
                contextFactory,
                workflowExecutor,
                _selectedApp.Id, 
                _selectedApp.Name);
            designerWindow.Owner = this;
            designerWindow.ShowDialog();
            
            LoadApps(); // Refresh after design changes
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open App Designer:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ManageTriggers_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;
        
        try
        {
            var triggersWindow = new TriggersWindow(_selectedApp.Id, _selectedApp.Name);
            triggersWindow.Owner = this;
            triggersWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Triggers window:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ManageComponents_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var componentTypeService = scope.ServiceProvider.GetRequiredService<IComponentTypeService>();
            
            var libraryWindow = new ComponentLibraryWindow(componentTypeService);
            libraryWindow.Owner = this;
            libraryWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Component Library:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ViewHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedApp == null) return;
        
        try
        {
            var historyWindow = new ExecutionHistoryWindow(
                _appService, 
                _selectedApp.Id, 
                _selectedApp.Name);
            historyWindow.Owner = this;
            historyWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Execution History:\n{ex.Message}", 
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        LoadApps();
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

    protected void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
