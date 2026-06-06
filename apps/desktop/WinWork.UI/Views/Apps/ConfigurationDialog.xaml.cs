using System.Windows;
using System.Windows.Input;
using WinWork.Core.Services;
using WinWork.UI.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace WinWork.UI.Views.Apps;

public partial class ConfigurationDialog : Window
{
    public string Configuration { get; private set; } = "{}";

    public ConfigurationDialog(string title, string currentConfiguration)
    {
        InitializeComponent();
        ApplyConsistentStyling();
        
        TitleText.Text = title;
        ConfigurationTextBox.Text = currentConfiguration;
    }

    private void OK_Click(object sender, RoutedEventArgs e)
    {
        Configuration = ConfigurationTextBox.Text;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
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
