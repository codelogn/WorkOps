using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class NotificationsWindow : Window
{
    public event EventHandler? MarkAllReadRequested;

    public NotificationsWindow(NotificationsViewModel viewModel)
    {
        // Add converters to resources BEFORE InitializeComponent
        Resources.Add("ZeroToCollapsedConverter", new ZeroToCollapsedConverter());
        Resources.Add("NullToVisibilityConverter", new NullToVisibilityConverter());
        Resources.Add("NotNullToVisibilityConverter", new NotNullToVisibilityConverter());
        
        InitializeComponent();
        WindowTracking.Track(this, "Notifications");
        DataContext = viewModel;

        viewModel.MarkAllReadRequested += (s, e) => MarkAllReadRequested?.Invoke(this, EventArgs.Empty);
        Loaded += async (_, __) => await viewModel.LoadAsync();

        // Apply consistent styling
        ApplyConsistentStyling();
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
        if (e.ChangedButton == MouseButton.Left)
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
            
        var maximizeButton = this.FindName("MaximizeButton") as Button;
        if (maximizeButton != null)
        {
            maximizeButton.Content = WindowState == WindowState.Maximized ? "🗗" : "🗖";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

/// <summary>
/// Converter that returns Collapsed when value is 0, Visible otherwise
/// </summary>
public class ZeroToCollapsedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int intValue)
        {
            return intValue > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converter that returns Visible when value is null, Collapsed otherwise
/// </summary>
public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value == null ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converter that returns Visible when value is not null, Collapsed otherwise
/// </summary>
public class NotNullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value != null ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
