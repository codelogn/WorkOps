using System.Threading.Tasks;
using System.Windows;
using WinWork.Core.Interfaces;

namespace WinWork.UI.Services;

/// <summary>
/// WPF implementation of modal service
/// </summary>
public class ModalService : IModalService
{
    public Task ShowModalAsync(string title, string message)
    {
        return Application.Current.Dispatcher.InvokeAsync(() =>
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }).Task;
    }

    public string? ShowInputDialog(string prompt, string title = "Input")
    {
        return Application.Current.Dispatcher.Invoke(() =>
        {
            // Create simple input dialog window
            var dialog = new Window
            {
                Title = title,
                Width = 400,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow
            };

            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(10) };
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });

            var label = new System.Windows.Controls.TextBlock
            {
                Text = prompt,
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = System.Windows.TextWrapping.Wrap
            };
            System.Windows.Controls.Grid.SetRow(label, 0);

            var textBox = new System.Windows.Controls.TextBox
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            System.Windows.Controls.Grid.SetRow(textBox, 1);

            var buttonPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            System.Windows.Controls.Grid.SetRow(buttonPanel, 2);

            var okButton = new System.Windows.Controls.Button
            {
                Content = "OK",
                Width = 75,
                Margin = new Thickness(0, 0, 5, 0),
                IsDefault = true
            };
            okButton.Click += (s, e) => dialog.DialogResult = true;

            var cancelButton = new System.Windows.Controls.Button
            {
                Content = "Cancel",
                Width = 75,
                IsCancel = true
            };

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);

            grid.Children.Add(label);
            grid.Children.Add(textBox);
            grid.Children.Add(buttonPanel);

            dialog.Content = grid;

            return dialog.ShowDialog() == true ? textBox.Text : null;
        });
    }

    public Task<string?> ShowInputAsync(string prompt, string defaultValue = "", string placeholder = "")
    {
        return Application.Current.Dispatcher.InvokeAsync(() =>
        {
            // Create simple input dialog window
            var dialog = new Window
            {
                Title = "Input",
                Width = 400,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow
            };

            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(10) };
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });

            var label = new System.Windows.Controls.TextBlock
            {
                Text = prompt,
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = System.Windows.TextWrapping.Wrap
            };
            System.Windows.Controls.Grid.SetRow(label, 0);

            var textBox = new System.Windows.Controls.TextBox
            {
                Text = defaultValue,
                Margin = new Thickness(0, 0, 0, 10)
            };
            System.Windows.Controls.Grid.SetRow(textBox, 1);

            var buttonPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            System.Windows.Controls.Grid.SetRow(buttonPanel, 2);

            var okButton = new System.Windows.Controls.Button
            {
                Content = "OK",
                Width = 75,
                Margin = new Thickness(0, 0, 5, 0),
                IsDefault = true
            };
            okButton.Click += (s, e) => dialog.DialogResult = true;

            var cancelButton = new System.Windows.Controls.Button
            {
                Content = "Cancel",
                Width = 75,
                IsCancel = true
            };

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);

            grid.Children.Add(label);
            grid.Children.Add(textBox);
            grid.Children.Add(buttonPanel);

            dialog.Content = grid;
            
            // Focus the text box and select all
            dialog.Loaded += (s, e) =>
            {
                textBox.Focus();
                textBox.SelectAll();
            };

            return dialog.ShowDialog() == true ? textBox.Text : null;
        }).Task;
    }

    public Task<ModalResult> ShowModalAsync(string title, string message, ModalButtons buttons, ModalIcon icon = ModalIcon.Information)
    {
        return Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var wpfButtons = buttons switch
            {
                ModalButtons.Ok => MessageBoxButton.OK,
                ModalButtons.OkCancel => MessageBoxButton.OKCancel,
                ModalButtons.YesNo => MessageBoxButton.YesNo,
                ModalButtons.YesNoCancel => MessageBoxButton.YesNoCancel,
                _ => MessageBoxButton.OK
            };

            var wpfIcon = icon switch
            {
                ModalIcon.None => MessageBoxImage.None,
                ModalIcon.Information => MessageBoxImage.Information,
                ModalIcon.Warning => MessageBoxImage.Warning,
                ModalIcon.Error => MessageBoxImage.Error,
                ModalIcon.Question => MessageBoxImage.Question,
                _ => MessageBoxImage.Information
            };

            var result = MessageBox.Show(message, title, wpfButtons, wpfIcon);

            return result switch
            {
                MessageBoxResult.OK => ModalResult.Ok,
                MessageBoxResult.Cancel => ModalResult.Cancel,
                MessageBoxResult.Yes => ModalResult.Yes,
                MessageBoxResult.No => ModalResult.No,
                _ => ModalResult.None
            };
        }).Task;
    }
}
