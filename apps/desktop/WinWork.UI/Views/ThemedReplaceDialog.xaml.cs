using System;
using System.Windows;
using System.Windows.Input;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class ThemedReplaceDialog : Window
{
    private readonly Func<string, string, int> _replaceAll;

    public ThemedReplaceDialog(string findText, Func<string, string, int> replaceAll)
    {
        InitializeComponent();
        _replaceAll = replaceAll ?? throw new ArgumentNullException(nameof(replaceAll));
        FindBox.Text = findText ?? string.Empty;

        Loaded += (_, _) =>
        {
            try
            {
                var settingsService =
                    (Application.Current as App)?.Services?
                        .GetService(typeof(WinWork.Core.Services.ISettingsService)) as WinWork.Core.Services.ISettingsService;
                WindowStylingHelper.ApplyModernChrome(this);
                WindowStylingHelper.ApplyConsistentStyling(this, settingsService);
            }
            catch { }

            FindBox.Focus();
            FindBox.SelectAll();
        };
    }

    /// <summary>Show Find and Replace. Returns true if Replace All ran at least once.</summary>
    public static bool Show(Window? owner, string findText, Func<string, string, int> replaceAll)
    {
        var dlg = new ThemedReplaceDialog(findText, replaceAll);
        if (owner != null)
            dlg.Owner = owner;
        dlg.ShowDialog();
        return true;
    }

    private void ReplaceAll_Click(object sender, RoutedEventArgs e)
    {
        var find = FindBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(find))
        {
            StatusLabel.Text = "Enter text to find.";
            return;
        }

        var count = _replaceAll(find, ReplaceBox.Text ?? string.Empty);
        StatusLabel.Text = count == 0 ? "No matches replaced." : $"Replaced in {count} cell(s).";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }
}
