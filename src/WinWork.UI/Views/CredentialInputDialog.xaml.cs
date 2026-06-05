using System.Windows;

namespace WinWork.UI.Views;

public partial class CredentialInputDialog : Window
{
    public string? Secret { get; private set; }

    public CredentialInputDialog(string title, string? username)
    {
        InitializeComponent();
        TitleLabel.Text = title;
        UsernameLabel.Text = string.IsNullOrWhiteSpace(username) ? string.Empty : $"Username: {username}";
        UsernameLabel.Visibility = string.IsNullOrWhiteSpace(username) ? Visibility.Collapsed : Visibility.Visible;
        SecretBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Secret = SecretBox.Password;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
        => DialogResult = false;
}
