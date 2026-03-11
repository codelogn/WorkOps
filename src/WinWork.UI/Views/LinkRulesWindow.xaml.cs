using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Views;

public partial class LinkRulesWindow : Window
{
    private readonly ILinkRuleService _ruleService;
    private readonly Link _link;

    public LinkRulesWindow(ILinkRuleService ruleService, Link link)
    {
        _ruleService = ruleService;
        _link = link;
        InitializeComponent();
        TitleText.Text = $"Rules — {link.Name}";
        Loaded += async (_, _) => await LoadRulesAsync();
    }

    private async Task LoadRulesAsync()
    {
        var rules = await _ruleService.GetByLinkIdAsync(_link.Id);
        var list = rules.ToList();
        RulesList.ItemsSource = list;
        EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RulesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var hasSelection = RulesList.SelectedItem != null;
        EditBtn.IsEnabled = hasSelection;
        DeleteBtn.IsEnabled = hasSelection;
        TestBtn.IsEnabled = hasSelection;
    }

    private void RulesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (RulesList.SelectedItem is LinkRule rule)
            OpenEditor(rule);
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        var rule = new LinkRule
        {
            Name = "New Rule",
            LinkId = _link.Id,
            TriggerEvent = RuleTriggerEvent.OnOpen,
            ConditionsJson = "[]"
        };
        OpenEditor(rule, isNew: true);
    }

    private void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesList.SelectedItem is LinkRule rule)
            OpenEditor(rule);
    }

    private async void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesList.SelectedItem is LinkRule rule)
        {
            var result = MessageBox.Show($"Delete rule '{rule.Name}'?", "Confirm Delete",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                await _ruleService.DeleteAsync(rule.Id);
                await LoadRulesAsync();
            }
        }
    }

    private async void TestRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesList.SelectedItem is LinkRule rule)
        {
            MessageBox.Show($"Rule '{rule.Name}' has {rule.Actions.Count} action(s).\n" +
                $"Trigger: {rule.TriggerEvent}\nEnabled: {rule.IsEnabled}\nConditions: {rule.ConditionsJson}",
                "Rule Details", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void EnableToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox cb && cb.DataContext is LinkRule rule)
        {
            rule.IsEnabled = cb.IsChecked == true;
            rule.UpdatedAt = DateTime.UtcNow;
            await _ruleService.UpdateAsync(rule);
        }
    }

    private void OpenEditor(LinkRule rule, bool isNew = false)
    {
        var editor = new LinkRuleEditorWindow(_ruleService, rule, isNew) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            _ = LoadRulesAsync();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else
            DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

public class ConditionCountConverter : IValueConverter
{
    public static readonly ConditionCountConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string json && !string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var count = doc.RootElement.GetArrayLength();
                return count == 0 ? "None" : $"{count} condition(s)";
            }
            catch { }
        }
        return "None";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
