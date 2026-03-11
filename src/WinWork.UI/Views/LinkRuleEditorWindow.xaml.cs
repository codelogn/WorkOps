using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Views;

public partial class LinkRuleEditorWindow : Window
{
    private readonly ILinkRuleService _ruleService;
    private readonly LinkRule _rule;
    private readonly bool _isNew;

    private static readonly string[] Fields =
        ["Name", "Url", "Description", "Notes", "Type", "Content", "AccessCount", "Status", "Command"];

    private static readonly string[] Operators =
        ["Contains", "NotContains", "Equals", "NotEquals", "StartsWith", "EndsWith",
         "Regex", "JsonPath", "GreaterThan", "LessThan", "IsEmpty", "IsNotEmpty"];

    public LinkRuleEditorWindow(ILinkRuleService ruleService, LinkRule rule, bool isNew)
    {
        _ruleService = ruleService;
        _rule = rule;
        _isNew = isNew;
        InitializeComponent();

        EditorTitle.Text = isNew ? "New Rule" : $"Edit — {rule.Name}";
        LoadTriggers();
        PopulateFields();
    }

    private void LoadTriggers()
    {
        foreach (var t in Enum.GetValues<RuleTriggerEvent>())
            TriggerCombo.Items.Add(new ComboBoxItem { Content = t.ToString(), Tag = t });
    }

    private void PopulateFields()
    {
        NameBox.Text = _rule.Name;
        DescBox.Text = _rule.Description ?? string.Empty;
        PriorityBox.Text = _rule.Priority.ToString();

        // Select trigger
        for (int i = 0; i < TriggerCombo.Items.Count; i++)
        {
            if (TriggerCombo.Items[i] is ComboBoxItem ci && ci.Tag is RuleTriggerEvent t && t == _rule.TriggerEvent)
            {
                TriggerCombo.SelectedIndex = i;
                break;
            }
        }

        // Select logic
        LogicCombo.SelectedIndex = _rule.ConditionLogic == "OR" ? 1 : 0;

        // Load conditions
        LoadConditions();

        // Load actions
        LoadActions();
    }

    #region Conditions

    private void LoadConditions()
    {
        ConditionsPanel.Children.Clear();
        try
        {
            if (!string.IsNullOrWhiteSpace(_rule.ConditionsJson))
            {
                using var doc = JsonDocument.Parse(_rule.ConditionsJson);
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    var field = el.TryGetProperty("Field", out var f) ? f.GetString() : "";
                    var op = el.TryGetProperty("Operator", out var o) ? o.GetString() : "Contains";
                    var val = el.TryGetProperty("Value", out var v) ? v.GetString() : "";
                    AddConditionRow(field, op, val);
                }
            }
        }
        catch { /* empty or invalid JSON */ }
    }

    private void AddCondition_Click(object sender, RoutedEventArgs e) => AddConditionRow("Name", "Contains", "");

    private void AddConditionRow(string? field, string? op, string? value)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Pixel) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Pixel) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28, GridUnitType.Pixel) });

        var fieldCombo = CreateCombo(Fields, field);
        Grid.SetColumn(fieldCombo, 0);
        row.Children.Add(fieldCombo);

        var opCombo = CreateCombo(Operators, op);
        Grid.SetColumn(opCombo, 2);
        row.Children.Add(opCombo);

        var valBox = new TextBox
        {
            Text = value ?? "",
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White
        };
        Grid.SetColumn(valBox, 4);
        row.Children.Add(valBox);

        var removeBtn = new Button
        {
            Content = "✕",
            Foreground = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 11,
            Padding = new Thickness(4, 2, 4, 2)
        };
        removeBtn.Click += (_, _) => ConditionsPanel.Children.Remove(row);
        Grid.SetColumn(removeBtn, 5);
        row.Children.Add(removeBtn);

        ConditionsPanel.Children.Add(row);
    }

    private string SerializeConditions()
    {
        var conditions = new List<object>();
        foreach (Grid row in ConditionsPanel.Children)
        {
            var fieldCombo = row.Children.OfType<ComboBox>().ElementAtOrDefault(0);
            var opCombo = row.Children.OfType<ComboBox>().ElementAtOrDefault(1);
            var valBox = row.Children.OfType<TextBox>().FirstOrDefault();

            var fieldText = (fieldCombo?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Name";
            var opText = (opCombo?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Contains";

            conditions.Add(new { Field = fieldText, Operator = opText, Value = valBox?.Text ?? "" });
        }
        return JsonSerializer.Serialize(conditions);
    }

    #endregion

    #region Actions

    private void LoadActions()
    {
        ActionsPanel.Children.Clear();
        if (_rule.Actions != null)
        {
            foreach (var action in _rule.Actions.OrderBy(a => a.SortOrder))
                AddActionRow(action.ActionType, action.ActionConfigJson, action.IsEnabled);
        }
    }

    private void AddAction_Click(object sender, RoutedEventArgs e)
        => AddActionRow(RuleActionType.Toast, "{}", true);

    private void AddActionRow(RuleActionType actionType, string configJson, bool isEnabled)
    {
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };

        // Header row: type combo + enable checkbox + remove button
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70, GridUnitType.Pixel) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28, GridUnitType.Pixel) });

        var typeCombo = new ComboBox
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12
        };
        foreach (var at in Enum.GetValues<RuleActionType>())
            typeCombo.Items.Add(new ComboBoxItem { Content = at.ToString(), Tag = at });
        // Select current
        for (int i = 0; i < typeCombo.Items.Count; i++)
        {
            if (typeCombo.Items[i] is ComboBoxItem ci && ci.Tag is RuleActionType t && t == actionType)
            {
                typeCombo.SelectedIndex = i;
                break;
            }
        }

        Grid.SetColumn(typeCombo, 0);
        header.Children.Add(typeCombo);

        var enableCb = new CheckBox
        {
            Content = "Enabled",
            Foreground = Brushes.White,
            IsChecked = isEnabled,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11
        };
        Grid.SetColumn(enableCb, 1);
        header.Children.Add(enableCb);

        var removeBtn = new Button
        {
            Content = "✕",
            Foreground = Brushes.White,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 11,
            Padding = new Thickness(4, 2, 4, 2)
        };
        removeBtn.Click += (_, _) => ActionsPanel.Children.Remove(row);
        Grid.SetColumn(removeBtn, 2);
        header.Children.Add(removeBtn);

        row.Children.Add(header);

        // Config JSON box
        var configBox = new TextBox
        {
            Text = FormatJson(configJson),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            FontFamily = new FontFamily("Consolas"),
            CaretBrush = Brushes.White,
            AcceptsReturn = true,
            MinHeight = 50,
            MaxHeight = 120,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 4, 0, 0),
            ToolTip = GetConfigHint(actionType)
        };
        row.Children.Add(configBox);

        // Update tooltip when type changes
        typeCombo.SelectionChanged += (_, _) =>
        {
            if (typeCombo.SelectedItem is ComboBoxItem ci && ci.Tag is RuleActionType at)
                configBox.ToolTip = GetConfigHint(at);
        };

        ActionsPanel.Children.Add(row);
    }

    private List<LinkRuleAction> CollectActions()
    {
        var actions = new List<LinkRuleAction>();
        int order = 0;
        foreach (StackPanel row in ActionsPanel.Children)
        {
            var header = row.Children.OfType<Grid>().FirstOrDefault();
            var configBox = row.Children.OfType<TextBox>().FirstOrDefault();
            if (header == null) continue;

            var typeCombo = header.Children.OfType<ComboBox>().FirstOrDefault();
            var enableCb = header.Children.OfType<CheckBox>().FirstOrDefault();

            var selectedType = RuleActionType.Toast;
            if (typeCombo?.SelectedItem is ComboBoxItem ci && ci.Tag is RuleActionType at)
                selectedType = at;

            actions.Add(new LinkRuleAction
            {
                LinkRuleId = _rule.Id,
                ActionType = selectedType,
                ActionConfigJson = configBox?.Text?.Trim() ?? "{}",
                SortOrder = order++,
                IsEnabled = enableCb?.IsChecked == true
            });
        }
        return actions;
    }

    private static string GetConfigHint(RuleActionType type) => type switch
    {
        RuleActionType.Toast or RuleActionType.Balloon or RuleActionType.CustomOverlay or RuleActionType.TextToSpeech
            => "{ \"title\": \"...\", \"message\": \"{Name} opened\" }\nPlaceholders: {Name}, {Url}, {Type}, {Content}",
        RuleActionType.Sound => "{ \"path\": \"C:\\\\path\\\\to\\\\sound.wav\" }",
        RuleActionType.ScreenFlash => "{ \"color\": \"#FF0000\", \"durationMs\": 500 }",
        RuleActionType.Webhook => "{ \"url\": \"https://...\", \"method\": \"POST\", \"body\": \"{Name} opened\" }",
        RuleActionType.Email => "{ \"to\": \"user@example.com\", \"subject\": \"...\", \"body\": \"...\",\n  \"smtpHost\": \"smtp.example.com\", \"smtpPort\": 587,\n  \"from\": \"...\", \"password\": \"...\" }",
        RuleActionType.Telegram => "{ \"botToken\": \"...\", \"chatId\": \"...\", \"message\": \"{Name} opened\" }",
        _ => "{}"
    };

    #endregion

    #region Save / Cancel

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            MessageBox.Show("Please enter a rule name.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
            NameBox.Focus();
            return;
        }

        _rule.Name = NameBox.Text.Trim();
        _rule.Description = string.IsNullOrWhiteSpace(DescBox.Text) ? null : DescBox.Text.Trim();

        if (TriggerCombo.SelectedItem is ComboBoxItem tci && tci.Tag is RuleTriggerEvent te)
            _rule.TriggerEvent = te;

        _rule.ConditionLogic = LogicCombo.SelectedIndex == 1 ? "OR" : "AND";

        if (int.TryParse(PriorityBox.Text, out var pri))
            _rule.Priority = pri;

        _rule.ConditionsJson = SerializeConditions();
        _rule.UpdatedAt = DateTime.UtcNow;

        // Collect actions
        var newActions = CollectActions();

        if (_isNew)
        {
            _rule.CreatedAt = DateTime.UtcNow;
            _rule.Actions = newActions;
            await _ruleService.CreateAsync(_rule);
        }
        else
        {
            // Clear and re-add actions
            _rule.Actions.Clear();
            foreach (var a in newActions)
            {
                a.LinkRuleId = _rule.Id;
                _rule.Actions.Add(a);
            }
            await _ruleService.UpdateAsync(_rule);
        }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    #endregion

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else
            DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static ComboBox CreateCombo(string[] items, string? selected)
    {
        var combo = new ComboBox
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#44FFFFFF")),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12
        };
        int selIdx = 0;
        for (int i = 0; i < items.Length; i++)
        {
            combo.Items.Add(new ComboBoxItem { Content = items[i] });
            if (string.Equals(items[i], selected, StringComparison.OrdinalIgnoreCase))
                selIdx = i;
        }
        combo.SelectedIndex = selIdx;
        return combo;
    }

    private static string FormatJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return json;
        }
    }
}
