using System.Windows;

namespace WinWork.UI.Views.Apps;

public partial class ConfigurationDialog : Window
{
    public string Configuration { get; private set; } = "{}";

    public ConfigurationDialog(string title, string currentConfiguration)
    {
        InitializeComponent();
        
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
}
