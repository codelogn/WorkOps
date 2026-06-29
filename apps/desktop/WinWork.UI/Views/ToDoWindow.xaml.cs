using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Models;
using WinWork.Core.Services;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class ToDoWindow : Window
{
    private readonly ToDoViewModel _viewModel;
    private IDataChangeNotifier? _changeNotifier;

    public event EventHandler<ToDoEditRequestEventArgs>? EditRequested;
    public event EventHandler? NewToDoRequested;

    public ToDoWindow(ToDoViewModel viewModel)
    {
        try
        {
            System.Diagnostics.Debug.WriteLine("ToDoWindow: Constructor started");
            
            InitializeComponent();
            System.Diagnostics.Debug.WriteLine("ToDoWindow: InitializeComponent completed");
            WindowTracking.Track(this, "ToDo");

            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            System.Diagnostics.Debug.WriteLine("ToDoWindow: ViewModel assigned");
            
            DataContext = _viewModel;
            System.Diagnostics.Debug.WriteLine("ToDoWindow: DataContext set");

            // Subscribe to ViewModel's events and bubble them up
            _viewModel.EditRequested += (s, e) => EditRequested?.Invoke(this, e);
            _viewModel.NewToDoRequested += (s, e) => NewToDoRequested?.Invoke(this, EventArgs.Empty);
            System.Diagnostics.Debug.WriteLine("ToDoWindow: Events subscribed");

            SubscribeToDataChanges();

            // Apply consistent styling
            try
            {
                ApplyConsistentStyling();
                System.Diagnostics.Debug.WriteLine("ToDoWindow: Styling applied");
            }
            catch (Exception stylingEx)
            {
                System.Diagnostics.Debug.WriteLine($"ToDoWindow: Styling error (non-critical): {stylingEx.Message}");
            }

            // Converters are now defined in XAML Window.Resources
            System.Diagnostics.Debug.WriteLine("ToDoWindow: Converters loaded from XAML");
            
            System.Diagnostics.Debug.WriteLine("ToDoWindow: Constructor completed successfully");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ToDoWindow: Constructor failed: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"ToDoWindow: Stack trace: {ex.StackTrace}");
            throw;
        }
    }

    private void SubscribeToDataChanges()
    {
        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        // This is a global to-do list. Reload when a ToDo link is added/edited elsewhere, or on any
        // delete (the deleted item's type is unknown, so refresh to be safe).
        if (e.Kind != DataChangeKind.Deleted && e.Link?.Type != LinkType.ToDo) return;
        Dispatcher.BeginInvoke(new Action(() => _ = _viewModel.LoadToDoItemsAsync()));
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged -= OnLinkChanged;
        base.OnClosed(e);
    }

    private void ApplyConsistentStyling()
    {
        try
        {
            // Get settings service from the main window if available
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;

            // Apply modern chrome effects
            WindowStylingHelper.ApplyModernChrome(this);

            // Apply consistent background and opacity from settings
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch
        {
            // If WindowStylingHelper fails, continue with default styling
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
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
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized 
            ? WindowState.Normal 
            : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void FilterListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel == null) return; // Guard against initialization events
        
        if (FilterListBox.SelectedItem is ListBoxItem selectedItem)
        {
            var filterTag = selectedItem.Tag?.ToString() ?? "All";
            _viewModel.SelectedFilter = filterTag;
        }
    }

    private void ToDoListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ToDoListView.SelectedItem is ToDoItemViewModel selectedItem)
        {
            EditRequested?.Invoke(this, new ToDoEditRequestEventArgs(selectedItem.Id));
        }
    }
}

/// <summary>
/// Converts IsCompleted boolean to color brush for status badge
/// </summary>
public class StatusToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool isCompleted)
        {
            return isCompleted 
                ? new SolidColorBrush(Color.FromRgb(46, 204, 113)) // LimeGreen for completed
                : new SolidColorBrush(Color.FromRgb(243, 156, 18)); // Orange for active
        }
        return new SolidColorBrush(Colors.Gray);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Inverts boolean to visibility (true = Collapsed, false = Visible)
/// </summary>
public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            return boolValue ? Visibility.Collapsed : Visibility.Visible;
        }
        return Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts boolean to visibility (true = Visible, false = Collapsed)
/// </summary>
public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            return boolValue ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
