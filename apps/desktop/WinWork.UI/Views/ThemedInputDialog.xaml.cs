using System.Windows;
using System.Windows.Input;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class ThemedInputDialog : Window
{
    public string? ResultText { get; private set; }

    public ThemedInputDialog(string title, string prompt, string defaultValue = "")
    {
        InitializeComponent();
        Title = title;
        TitleLabel.Text = title;
        PromptLabel.Text = prompt;
        InputBox.Text = defaultValue ?? string.Empty;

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

            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    /// <summary>Show a themed input dialog. Returns null if cancelled.</summary>
    public static string? Prompt(Window? owner, string title, string prompt, string defaultValue = "")
    {
        var dlg = new ThemedInputDialog(title, prompt, defaultValue);
        if (owner != null)
            dlg.Owner = owner;
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ResultText = InputBox.Text;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }
}
