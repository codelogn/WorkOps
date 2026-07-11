using System.Windows;
using System.Windows.Input;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class ThemedConfirmDialog : Window
{
    public bool Confirmed { get; private set; }

    public ThemedConfirmDialog(string title, string message, string yesText = "Yes", string noText = "No")
    {
        InitializeComponent();
        Title = title;
        TitleLabel.Text = title;
        MessageLabel.Text = message;
        YesButton.Content = yesText;
        NoButton.Content = noText;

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

            YesButton.Focus();
        };
    }

    /// <summary>Show a themed Yes/No dialog. Returns true if Yes.</summary>
    public static bool Confirm(Window? owner, string title, string message, string yesText = "Yes", string noText = "No")
    {
        var dlg = new ThemedConfirmDialog(title, message, yesText, noText);
        if (owner != null)
            dlg.Owner = owner;
        return dlg.ShowDialog() == true && dlg.Confirmed;
    }

    private void Yes_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
    }

    private void No_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Confirmed = false;
            DialogResult = false;
            e.Handled = true;
        }
    }
}
