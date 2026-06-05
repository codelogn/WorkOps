using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Views;

public class WorkspaceItem
{
    public required Link Link { get; init; }
    public required string Display { get; init; }
    public override string ToString() => Display;
}

public partial class TerminalPickerWindow : Window
{
    private readonly string _folderPath;
    private readonly ObservableCollection<WorkspaceItem> _items = new();

    public TerminalPickerWindow(string folderPath, IEnumerable<Link> terminalsLinks)
    {
        _folderPath = folderPath;
        InitializeComponent();

        FolderLabel.Text = folderPath;
        foreach (var link in terminalsLinks.OrderBy(l => l.SortOrder))
        {
            var config = TerminalsConfig.FromJson(link.TerminalsConfigJson);
            var ssh = config?.Profiles.Count(p => p.Mode == TerminalProfileMode.SSH) ?? 0;
            var local = config?.Profiles.Count(p => p.Mode == TerminalProfileMode.Local) ?? 0;
            var parts = new List<string>();
            if (ssh > 0) parts.Add($"{ssh} SSH");
            if (local > 0) parts.Add($"{local} local");
            var summary = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : string.Empty;
            _items.Add(new WorkspaceItem { Link = link, Display = $"● {link.Name}{summary}" });
        }

        WorkspaceList.ItemsSource = _items;
        if (_items.Count > 0)
        {
            WorkspaceList.SelectedIndex = 0;
        }
        else
        {
            // No saved workspaces — show hint, hide the empty list and Open button
            WorkspaceList.Visibility = Visibility.Collapsed;
            EmptyHint.Visibility = Visibility.Visible;
            ListHeader.Text = "Saved workspaces:";
            OpenButton.Visibility = Visibility.Collapsed;
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e) => OpenSelected();
    private void WorkspaceList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenSelected();
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenSelected()
    {
        if (WorkspaceList.SelectedItem is not WorkspaceItem item) return;

        var config = TerminalsConfig.FromJson(item.Link.TerminalsConfigJson) ?? TerminalsConfig.CreateDefault();
        var profiles = config.Profiles.OrderBy(p => p.Order).Take(Math.Max(1, config.MaxAutoOpenTabs)).ToList();
        try
        {
            WinWork.Core.Services.ExternalTerminalLauncher.LaunchWorkspace(profiles, _folderPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        Close();
    }

    private void OpenNew_Click(object sender, RoutedEventArgs e)
    {
        var shellName = (ShellCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "powershell";
        var shell = shellName switch
        {
            "cmd" => LocalShell.Cmd,
            "pwsh" => LocalShell.Pwsh,
            "wsl" => LocalShell.Wsl,
            _ => LocalShell.PowerShell
        };

        try
        {
            WinWork.Core.Services.ExternalTerminalLauncher.LaunchLocal(
                new LocalProfileConfig { Shell = shell, StartupDirectory = _folderPath },
                _folderPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not start {shellName}:\n{ex.Message}", "WinWork Terminal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Close();
    }
}
