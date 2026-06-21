using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinWork.Models;
using WinWork.UI.ViewModels;
using WinWork.UI.Views;

namespace WinWork.UI.Controls;

/// <summary>
/// Shared edit form content — hosted by both LinkDialog (popup) and MainWindow (inline panel).
/// DataContext must always be a LinkDialogViewModel.
/// </summary>
public partial class LinkEditFormControl : System.Windows.Controls.UserControl
{
    public LinkEditFormControl()
    {
        InitializeComponent();
    }

    private LinkDialogViewModel? GetViewModel() => DataContext as LinkDialogViewModel;
    private Window? GetOwnerWindow() => Window.GetWindow(this);

    // ── Context menu handlers ────────────────────────────────────────────────

    private void OpenInBrowser_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            if (markdownTextBox == null) return;

            var text = markdownTextBox.SelectedText?.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show("Please select text to open in browser.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                text = "https://" + text;

            Process.Start(new ProcessStartInfo { FileName = text, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in browser: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenInTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var menuItem = sender as MenuItem;
            var contextMenu = menuItem?.Parent as ContextMenu;
            var markdownTextBox = contextMenu?.PlacementTarget as WinWork.UI.Controls.MarkdownTextBox;
            if (markdownTextBox == null) return;

            var command = markdownTextBox.SelectedText?.Trim();
            if (string.IsNullOrWhiteSpace(command))
            {
                MessageBox.Show("Please select text to open in terminal.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "wt.exe",
                Arguments = $"powershell.exe -NoExit -Command \"{command}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open in terminal: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ── Cron presets ─────────────────────────────────────────────────────────

    private void CronPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string cron)
            if (GetViewModel() is { } vm) vm.CronSchedule = cron;
    }

    // ── Configure dialogs ────────────────────────────────────────────────────

    private void ConfigureEventAutomation_Click(object sender, RoutedEventArgs e)
    {
        if (GetViewModel() is not { } vm) return;
        var config = vm.EventAutomationConfig ?? EventAutomationConfig.CreateDefault();
        var editor = new EventAutomationEditorWindow(config) { Owner = GetOwnerWindow() };
        if (editor.ShowDialog() == true)
            vm.EventAutomationConfig = editor.ResultConfig;
    }

    private void ConfigureWebService_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (GetViewModel() is not { } vm) return;
            var config = vm.WebServiceConfig ?? WebServiceConfig.CreateDefault();
            var editor = new WebServiceEditorWindow(config) { Owner = GetOwnerWindow() };
            if (editor.ShowDialog() == true)
                vm.WebServiceConfig = editor.ResultConfig;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening Web Service editor:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ConfigureTerminals_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (GetViewModel() is not { } vm) return;
            var linkId = vm.IsEditMode ? vm.GetOriginalLinkId() : 0;
            var config = vm.TerminalsConfig ?? TerminalsConfig.CreateDefault();
            var editor = new TerminalsEditorWindow(config, linkId) { Owner = GetOwnerWindow() };
            if (editor.ShowDialog() == true)
                vm.TerminalsConfig = editor.ResultConfig;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening Terminal Workspace editor:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ConfigureServer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (GetViewModel() is not { } vm) return;
            var linkId = vm.IsEditMode ? vm.GetOriginalLinkId() : 0;
            var config = vm.ServerConfig ?? ServerConfig.CreateDefault();
            var editor = new ServerEditorWindow(config, linkId) { Owner = GetOwnerWindow() };
            if (editor.ShowDialog() == true)
                vm.ServerConfig = editor.ResultConfig;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening Server editor:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ── Sticky Note color pickers ─────────────────────────────────────────────

    private void StickyBgColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string hex && GetViewModel() is { } vm)
            vm.StickyNoteColor = hex;
    }

    private void StickyBgColorCustom_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (GetViewModel() is not { } vm) return;
        var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(vm.StickyNoteColor);
            dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        }
        catch { }
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            vm.StickyNoteColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
    }

    private void StickyFontColor_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string hex && GetViewModel() is { } vm)
            vm.StickyNoteFontColor = hex;
    }

    private void StickyFontColorCustom_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (GetViewModel() is not { } vm) return;
        var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(vm.StickyNoteFontColor);
            dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        }
        catch { }
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            vm.StickyNoteFontColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
    }
}
