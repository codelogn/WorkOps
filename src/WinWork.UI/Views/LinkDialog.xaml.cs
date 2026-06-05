using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using WinWork.UI.ViewModels;
using WinWork.UI.Utils;
using WinWork.Core.Interfaces;
using WinWork.Models;
using System.Windows.Threading;
using System.Diagnostics;

namespace WinWork.UI.Views;

/// <summary>
/// Interaction logic for LinkDialog.xaml
/// </summary>
public partial class LinkDialog : Window
{
    public LinkDialogViewModel ViewModel => (LinkDialogViewModel)DataContext;

    public LinkDialog(LinkDialogViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

    // Subscribe to events
    // Note: do NOT subscribe to LinkSaved here. The host (MainWindow) will perform the save
    // operation and close the dialog on success. This prevents the dialog from closing
    // prematurely when validation fails during the save process.
    viewModel.DialogCancelled += OnDialogCancelled;
    viewModel.LinkDeleted += OnLinkDeleted;
    viewModel.PropertyChanged += ViewModel_PropertyChanged;

        // Log initial visibility and VM state for diagnostics
        // Defer a visibility/log refresh until after the window has fully loaded and layout pass completed.
        this.Loaded += (s, e) =>
        {
            // Use BeginInvoke to allow bindings and DataTriggers to settle, then force a layout update and log.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    // Force layout update
                    this.UpdateLayout();
                }
                catch { }
                LogVisibilityAndState();
            }), DispatcherPriority.Loaded);
        };
        
        // Apply consistent styling using WindowStylingHelper
        ApplyConsistentStyling();
    }

    private async void ApplyConsistentStyling()
    {
        try
        {
            // Get settings service from the main window if available
            var mainWindow = Application.Current.MainWindow as MainWindow;
            var settingsService = mainWindow?.ViewModel?.SettingsService;

            // Apply modern chrome effects
            WindowStylingHelper.ApplyModernChrome(this);

            // Apply consistent background and opacity
            WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
        }
        catch { }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Double-click to maximize/restore
            WindowState = WindowState == WindowState.Maximized 
                ? WindowState.Normal 
                : WindowState.Maximized;
        }
        else
        {
            // Single click to drag
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LinkDialogViewModel.SelectedLinkType))
        {
            LogVisibilityAndState();
        }
    }

    private void LogVisibilityAndState()
    {
        try
        {
            var vm = DataContext as LinkDialogViewModel;
            
            // Use FindName to safely get the panels
            var terminalPanel = FindName("TerminalPanel") as FrameworkElement;
            var urlPanel = FindName("UrlPanel") as FrameworkElement;
            var browseFolderBtn = FindName("BrowseFolderButton") as FrameworkElement;
            var browseFileBtn = FindName("BrowseFileButton") as FrameworkElement;
            var browseAppBtn = FindName("BrowseApplicationButton") as FrameworkElement;
            
            var msg1 = $"LinkDialog: TerminalPanel.Visibility={terminalPanel?.Visibility ?? Visibility.Collapsed}";
            var msg2 = $"LinkDialog: UrlPanel.Visibility={urlPanel?.Visibility ?? Visibility.Collapsed}";
            System.Diagnostics.Debug.WriteLine(msg1);
            System.Diagnostics.Debug.WriteLine(msg2);
            // Also write to the persistent debug log for later inspection
            FileLogger.Log(msg1);
            FileLogger.Log(msg2);
            if (vm != null)
            {
                var vmMsg = $"VM: SelectedLinkType={vm.SelectedLinkType}, TerminalType='{vm.TerminalType}', Url='{vm.Url}', Command='{vm.Command}'";
                System.Diagnostics.Debug.WriteLine(vmMsg);
                FileLogger.Log(vmMsg);
                // Log the viewmodel browse properties and actual UI button visibility (if found)
                var vmBrowseMsg = $"VM BrowseVisibilities: BrowseFile={vm.BrowseFileVisibility}, BrowseFolder={vm.BrowseFolderVisibility}, BrowseApp={vm.BrowseApplicationVisibility}";
                FileLogger.Log(vmBrowseMsg);
                var btnMsg = $"Buttons: BrowseFileBtn={browseFileBtn?.Visibility ?? Visibility.Collapsed}, BrowseFolderBtn={browseFolderBtn?.Visibility ?? Visibility.Collapsed}, BrowseAppBtn={browseAppBtn?.Visibility ?? Visibility.Collapsed}";
                FileLogger.Log(btnMsg);
            }
        }
        catch { }
    }

    // Intentionally do not close the dialog on LinkSaved here. MainWindow will handle saving
    // and will close the dialog only when the save completes successfully.

    private void OnDialogCancelled(object? sender, EventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnLinkDeleted(object? sender, LinkDeleteEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Unsubscribe from events to prevent memory leaks
        // LinkSaved was not subscribed here by design
        ViewModel.DialogCancelled -= OnDialogCancelled;
        ViewModel.LinkDeleted -= OnLinkDeleted;
        
        base.OnClosed(e);
    }

    private void OpenInBrowser_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            
            if (markdownTextBox != null)
            {
                var selectedText = markdownTextBox.SelectedText;
                
                if (string.IsNullOrWhiteSpace(selectedText))
                {
                    MessageBox.Show("Please select text to open in browser.", "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Add https:// if no protocol specified
                string url = selectedText.Trim();
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && 
                    !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "https://" + url;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in browser: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenInTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            
            if (markdownTextBox != null)
            {
                var selectedText = markdownTextBox.SelectedText;
                
                if (string.IsNullOrWhiteSpace(selectedText))
                {
                    MessageBox.Show("Please select text to open in terminal.", "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Open in Windows Terminal with the selected text as a command
                string command = selectedText.Trim();
                
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"powershell.exe -NoExit -Command \"{command}\"",
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in terminal: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CronPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem && menuItem.Tag is string cronExpression)
        {
            var viewModel = DataContext as ViewModels.LinkDialogViewModel;
            if (viewModel != null)
            {
                viewModel.CronSchedule = cronExpression;
            }
        }
    }

    private void ConfigureEventAutomation_Click(object sender, RoutedEventArgs e)
    {
        var viewModel = DataContext as ViewModels.LinkDialogViewModel;
        if (viewModel == null) return;

        var config = viewModel.EventAutomationConfig ?? EventAutomationConfig.CreateDefault();
        var editor = new EventAutomationEditorWindow(config) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            viewModel.EventAutomationConfig = editor.ResultConfig;
        }
    }

    private void ConfigureWebService_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var viewModel = DataContext as ViewModels.LinkDialogViewModel;
            if (viewModel == null) return;

            var config = viewModel.WebServiceConfig ?? WebServiceConfig.CreateDefault();
            var editor = new WebServiceEditorWindow(config) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                viewModel.WebServiceConfig = editor.ResultConfig;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening Web Service editor:\n{ex.Message}\n\n{ex.InnerException?.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ConfigureTerminals_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var viewModel = DataContext as ViewModels.LinkDialogViewModel;
            if (viewModel == null) return;

            var linkId = (viewModel.IsEditMode ? viewModel.GetOriginalLinkId() : 0);
            var config = viewModel.TerminalsConfig ?? TerminalsConfig.CreateDefault();
            var editor = new TerminalsEditorWindow(config, linkId) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                viewModel.TerminalsConfig = editor.ResultConfig;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening Terminal Workspace editor:\n{ex.Message}\n\n{ex.InnerException?.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StickyBgColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string hex)
        {
            var viewModel = DataContext as ViewModels.LinkDialogViewModel;
            if (viewModel != null)
                viewModel.StickyNoteColor = hex;
        }
    }

    private void StickyBgColorCustom_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var viewModel = DataContext as ViewModels.LinkDialogViewModel;
        if (viewModel == null) return;

        var dlg = new System.Windows.Forms.ColorDialog();
        try
        {
            var current = (Color)ColorConverter.ConvertFromString(viewModel.StickyNoteColor);
            dlg.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
        }
        catch { }
        dlg.FullOpen = true;
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            viewModel.StickyNoteColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        }
    }

    private void StickyFontColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string hex)
        {
            var viewModel = DataContext as ViewModels.LinkDialogViewModel;
            if (viewModel != null)
                viewModel.StickyNoteFontColor = hex;
        }
    }

    private void StickyFontColorCustom_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var viewModel = DataContext as ViewModels.LinkDialogViewModel;
        if (viewModel == null) return;

        var dlg = new System.Windows.Forms.ColorDialog();
        try
        {
            var current = (Color)ColorConverter.ConvertFromString(viewModel.StickyNoteFontColor);
            dlg.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
        }
        catch { }
        dlg.FullOpen = true;
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            viewModel.StickyNoteFontColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        }
    }
}
