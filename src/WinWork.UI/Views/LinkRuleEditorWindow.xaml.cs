using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.UI.Views;

public partial class LinkRuleEditorWindow : Window
{
    private readonly ILinkRuleService _ruleService;
    private readonly LinkRule _rule;
    private readonly bool _isNew;

    // Condition fields grouped: Link Properties vs Runtime Data
    private static readonly string[] LinkPropertyFields =
        ["Name", "Url", "Description", "Notes", "Type", "Status", "Command"];
    private static readonly string[] RuntimeFields =
        ["Content", "AccessCount"];

    private static readonly string[] Operators =
        ["Contains", "NotContains", "Equals", "NotEquals", "StartsWith", "EndsWith",
         "Regex", "JsonPath", "GreaterThan", "LessThan", "IsEmpty", "IsNotEmpty"];

    private static readonly string[] ColorPresets =
        ["#FF0000", "#FF6600", "#FFCC00", "#33CC33", "#3399FF", "#9966FF", "#FF66CC", "#FFFFFF"];
    private static readonly string[] ColorPresetNames =
        ["Red", "Orange", "Yellow", "Green", "Blue", "Purple", "Pink", "White"];

    private static readonly SolidColorBrush FieldBg = new((Color)ColorConverter.ConvertFromString("#33FFFFFF"));
    private static readonly SolidColorBrush FieldBorder = new((Color)ColorConverter.ConvertFromString("#44FFFFFF"));
    private static readonly SolidColorBrush AccentBlue = new((Color)ColorConverter.ConvertFromString("#6EC6FF"));
    private static readonly SolidColorBrush SeparatorFg = new((Color)ColorConverter.ConvertFromString("#66FFFFFF"));
    private static readonly SolidColorBrush HintFg = new((Color)ColorConverter.ConvertFromString("#66FFFFFF"));
    private const string PlaceholderHint = "Placeholders: {Name}, {Url}, {Type}, {Content}, {Id}, {AccessCount}";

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

        for (int i = 0; i < TriggerCombo.Items.Count; i++)
        {
            if (TriggerCombo.Items[i] is ComboBoxItem ci && ci.Tag is RuleTriggerEvent t && t == _rule.TriggerEvent)
            {
                TriggerCombo.SelectedIndex = i;
                break;
            }
        }

        LogicCombo.SelectedIndex = _rule.ConditionLogic == "OR" ? 1 : 0;
        LoadConditions();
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

        var fieldCombo = CreateGroupedFieldCombo(field);
        Grid.SetColumn(fieldCombo, 0);
        row.Children.Add(fieldCombo);

        var opCombo = CreateCombo(Operators, op);
        Grid.SetColumn(opCombo, 2);
        row.Children.Add(opCombo);

        var valBox = new TextBox
        {
            Text = value ?? "",
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White
        };
        Grid.SetColumn(valBox, 4);
        row.Children.Add(valBox);

        var removeBtn = CreateRemoveButton();
        removeBtn.Click += (_, _) => ConditionsPanel.Children.Remove(row);
        Grid.SetColumn(removeBtn, 5);
        row.Children.Add(removeBtn);

        ConditionsPanel.Children.Add(row);
    }

    private static ComboBox CreateGroupedFieldCombo(string? selected)
    {
        var combo = new ComboBox
        {
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12
        };

        // Group header: Link Properties
        combo.Items.Add(new ComboBoxItem
        {
            Content = "── Link Properties ──",
            IsEnabled = false,
            Foreground = SeparatorFg,
            FontSize = 10,
            FontStyle = FontStyles.Italic
        });

        int selIdx = -1;
        int idx = 1; // skip the header
        foreach (var f in LinkPropertyFields)
        {
            combo.Items.Add(new ComboBoxItem { Content = f, Foreground = Brushes.White });
            if (string.Equals(f, selected, StringComparison.OrdinalIgnoreCase))
                selIdx = idx;
            idx++;
        }

        // Group header: Runtime Data
        combo.Items.Add(new ComboBoxItem
        {
            Content = "── Runtime Data ──",
            IsEnabled = false,
            Foreground = SeparatorFg,
            FontSize = 10,
            FontStyle = FontStyles.Italic
        });
        idx++;

        foreach (var f in RuntimeFields)
        {
            combo.Items.Add(new ComboBoxItem { Content = f, Foreground = AccentBlue });
            if (string.Equals(f, selected, StringComparison.OrdinalIgnoreCase))
                selIdx = idx;
            idx++;
        }

        combo.SelectedIndex = selIdx >= 0 ? selIdx : 1; // default to "Name"
        return combo;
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
        var config = ParseConfig(configJson);
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        // Header row: type combo + enable checkbox + remove button
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70, GridUnitType.Pixel) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28, GridUnitType.Pixel) });

        var typeCombo = new ComboBox
        {
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12
        };
        foreach (var at in Enum.GetValues<RuleActionType>())
            typeCombo.Items.Add(new ComboBoxItem { Content = at.ToString(), Tag = at });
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

        var removeBtn = CreateRemoveButton();
        removeBtn.Click += (_, _) => ActionsPanel.Children.Remove(row);
        Grid.SetColumn(removeBtn, 2);
        header.Children.Add(removeBtn);

        row.Children.Add(header);

        // Dynamic config panel (Tag="ConfigPanel" so we can find it later)
        var configPanel = BuildActionConfigPanel(actionType, config);
        configPanel.Tag = "ConfigPanel";
        configPanel.Margin = new Thickness(0, 4, 0, 0);
        row.Children.Add(configPanel);

        // When type changes, rebuild config panel preserving shared keys
        typeCombo.SelectionChanged += (_, _) =>
        {
            if (typeCombo.SelectedItem is ComboBoxItem ci && ci.Tag is RuleActionType newType)
            {
                // Collect current values before rebuilding
                var currentConfig = CollectConfigFromPanel(row);
                var oldPanel = row.Children.OfType<StackPanel>()
                    .FirstOrDefault(p => p.Tag as string == "ConfigPanel");
                if (oldPanel != null)
                    row.Children.Remove(oldPanel);

                var newPanel = BuildActionConfigPanel(newType, currentConfig);
                newPanel.Tag = "ConfigPanel";
                newPanel.Margin = new Thickness(0, 4, 0, 0);
                row.Children.Add(newPanel);
            }
        };

        ActionsPanel.Children.Add(row);
    }

    private StackPanel BuildActionConfigPanel(RuleActionType type, Dictionary<string, string> config)
    {
        var panel = new StackPanel();

        switch (type)
        {
            case RuleActionType.Toast:
            case RuleActionType.Balloon:
            case RuleActionType.CustomOverlay:
                AddLabeledField(panel, "Title", "title", GetVal(config, "title", ""), false);
                AddLabeledField(panel, "Message", "message", GetVal(config, "message", ""), false);
                AddPlaceholderHint(panel);
                break;

            case RuleActionType.TextToSpeech:
                AddLabeledField(panel, "Message", "message", GetVal(config, "message", "{Name} opened"), false);
                AddPlaceholderHint(panel);
                break;

            case RuleActionType.Sound:
                AddSoundField(panel, GetVal(config, "path", ""));
                break;

            case RuleActionType.ScreenFlash:
                AddColorField(panel, GetVal(config, "color", "#FF0000"));
                AddLabeledField(panel, "Duration (ms)", "durationMs", GetVal(config, "durationMs", "500"), false);
                break;

            case RuleActionType.Webhook:
                AddLabeledField(panel, "URL", "url", GetVal(config, "url", ""), false);
                AddMethodCombo(panel, GetVal(config, "method", "POST"));
                AddLabeledField(panel, "Body", "body", GetVal(config, "body", ""), true);
                AddPlaceholderHint(panel);
                break;

            case RuleActionType.Email:
                AddLabeledField(panel, "To", "to", GetVal(config, "to", ""), false);
                AddLabeledField(panel, "Subject", "subject", GetVal(config, "subject", ""), false);
                AddLabeledField(panel, "Body", "body", GetVal(config, "body", ""), true);
                AddPlaceholderHint(panel);
                AddSeparator(panel, "SMTP Settings");
                AddLabeledField(panel, "SMTP Host", "smtpHost", GetVal(config, "smtpHost", ""), false);
                AddLabeledField(panel, "SMTP Port", "smtpPort", GetVal(config, "smtpPort", "587"), false);
                AddLabeledField(panel, "From", "from", GetVal(config, "from", ""), false);
                AddPasswordField(panel, "Password", "password", GetVal(config, "password", ""));
                break;

            case RuleActionType.Telegram:
                AddPasswordField(panel, "Bot Token", "botToken", GetVal(config, "botToken", ""));
                AddLabeledField(panel, "Chat ID", "chatId", GetVal(config, "chatId", ""), false);
                AddLabeledField(panel, "Message", "message", GetVal(config, "message", "{Name} opened"), false);
                AddPlaceholderHint(panel);
                break;
        }

        return panel;
    }

    #region Config Field Builders

    private static void AddLabeledField(StackPanel panel, string label, string configKey, string value, bool multiLine)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFFFFFF")),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 2)
        });

        var tb = new TextBox
        {
            Text = value,
            Tag = configKey,
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White,
            AcceptsReturn = multiLine,
            TextWrapping = multiLine ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiLine ? 40 : 0,
            MaxHeight = multiLine ? 80 : double.PositiveInfinity,
            VerticalScrollBarVisibility = multiLine ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
        };
        panel.Children.Add(tb);
    }

    private static void AddPasswordField(StackPanel panel, string label, string configKey, string value)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFFFFFF")),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 2)
        });

        var pb = new PasswordBox
        {
            Tag = configKey,
            Password = value,
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White
        };
        panel.Children.Add(pb);
    }

    private void AddSoundField(StackPanel panel, string path)
    {
        panel.Children.Add(new TextBlock
        {
            Text = "Audio File (.wav)",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFFFFFF")),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 2)
        });

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80, GridUnitType.Pixel) });

        var pathBox = new TextBox
        {
            Text = path,
            Tag = "path",
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White,
            IsReadOnly = true
        };
        Grid.SetColumn(pathBox, 0);
        row.Children.Add(pathBox);

        var browseBtn = new Button
        {
            Content = "Browse…",
            Foreground = Brushes.White,
            Background = FieldBg,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 11,
            Cursor = Cursors.Hand,
            Margin = new Thickness(4, 0, 0, 0)
        };
        browseBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog
            {
                Filter = "WAV Audio Files|*.wav|All Files|*.*",
                Title = "Select Audio File"
            };
            if (dlg.ShowDialog() == true)
                pathBox.Text = dlg.FileName;
        };
        Grid.SetColumn(browseBtn, 1);
        row.Children.Add(browseBtn);

        panel.Children.Add(row);
    }

    private void AddColorField(StackPanel panel, string currentColor)
    {
        panel.Children.Add(new TextBlock
        {
            Text = "Flash Color",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFFFFFF")),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 2)
        });

        // Color input row: text box + preview
        var inputRow = new Grid();
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30, GridUnitType.Pixel) });

        var colorBox = new TextBox
        {
            Text = currentColor,
            Tag = "color",
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            CaretBrush = Brushes.White
        };
        Grid.SetColumn(colorBox, 0);
        inputRow.Children.Add(colorBox);

        var preview = new Rectangle
        {
            Width = 24,
            Height = 24,
            RadiusX = 3,
            RadiusY = 3,
            Stroke = FieldBorder,
            StrokeThickness = 1,
            Margin = new Thickness(4, 0, 0, 0),
            Fill = TryParseBrush(currentColor)
        };
        Grid.SetColumn(preview, 1);
        inputRow.Children.Add(preview);

        // Update preview when text changes
        colorBox.TextChanged += (_, _) => preview.Fill = TryParseBrush(colorBox.Text);

        panel.Children.Add(inputRow);

        // Preset color palette
        var palette = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        for (int i = 0; i < ColorPresets.Length; i++)
        {
            var color = ColorPresets[i];
            var name = ColorPresetNames[i];
            var swatch = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 4, 4),
                Cursor = Cursors.Hand,
                ToolTip = name,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };
            swatch.Content = new Rectangle
            {
                Width = 22,
                Height = 22,
                RadiusX = 3,
                RadiusY = 3,
                Fill = TryParseBrush(color),
                Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#66FFFFFF")),
                StrokeThickness = 1
            };
            swatch.Click += (_, _) =>
            {
                colorBox.Text = color;
                preview.Fill = TryParseBrush(color);
            };
            palette.Children.Add(swatch);
        }
        panel.Children.Add(palette);
    }

    private static void AddMethodCombo(StackPanel panel, string currentMethod)
    {
        panel.Children.Add(new TextBlock
        {
            Text = "HTTP Method",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFFFFFF")),
            FontSize = 11,
            Margin = new Thickness(0, 4, 0, 2)
        });

        var combo = new ComboBox
        {
            Tag = "method",
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12
        };
        string[] methods = ["GET", "POST", "PUT", "DELETE"];
        int selIdx = 0;
        for (int i = 0; i < methods.Length; i++)
        {
            combo.Items.Add(new ComboBoxItem { Content = methods[i] });
            if (string.Equals(methods[i], currentMethod, StringComparison.OrdinalIgnoreCase))
                selIdx = i;
        }
        combo.SelectedIndex = selIdx;
        panel.Children.Add(combo);
    }

    private static void AddPlaceholderHint(StackPanel panel)
    {
        panel.Children.Add(new TextBlock
        {
            Text = PlaceholderHint,
            Foreground = HintFg,
            FontSize = 10,
            FontStyle = FontStyles.Italic,
            Margin = new Thickness(0, 2, 0, 0)
        });
    }

    private static void AddSeparator(StackPanel panel, string label)
    {
        var sep = new Grid { Margin = new Thickness(0, 8, 0, 2) };
        sep.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sep.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        sep.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = SeparatorFg,
            FontSize = 10,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });

        var line = new Rectangle
        {
            Height = 1,
            Fill = SeparatorFg,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(line, 1);
        sep.Children.Add(line);

        panel.Children.Add(sep);
    }

    #endregion

    private Dictionary<string, string> CollectConfigFromPanel(StackPanel actionRow)
    {
        var config = new Dictionary<string, string>();
        var configPanel = actionRow.Children.OfType<StackPanel>()
            .FirstOrDefault(p => p.Tag as string == "ConfigPanel");
        if (configPanel == null) return config;

        CollectFromChildren(configPanel, config);
        return config;
    }

    private static void CollectFromChildren(Panel parent, Dictionary<string, string> config)
    {
        foreach (var child in parent.Children)
        {
            switch (child)
            {
                case TextBox tb when tb.Tag is string key && !string.IsNullOrEmpty(key):
                    config[key] = tb.Text;
                    break;
                case PasswordBox pb when pb.Tag is string pkey && !string.IsNullOrEmpty(pkey):
                    config[pkey] = pb.Password;
                    break;
                case ComboBox cb when cb.Tag is string ckey && !string.IsNullOrEmpty(ckey):
                    config[ckey] = (cb.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
                    break;
                case Panel p:
                    CollectFromChildren(p, config);
                    break;
            }
        }
    }

    private List<LinkRuleAction> CollectActions()
    {
        var actions = new List<LinkRuleAction>();
        int order = 0;
        foreach (StackPanel row in ActionsPanel.Children)
        {
            var header = row.Children.OfType<Grid>().FirstOrDefault();
            if (header == null) continue;

            var typeCombo = header.Children.OfType<ComboBox>().FirstOrDefault();
            var enableCb = header.Children.OfType<CheckBox>().FirstOrDefault();

            var selectedType = RuleActionType.Toast;
            if (typeCombo?.SelectedItem is ComboBoxItem ci && ci.Tag is RuleActionType at)
                selectedType = at;

            var config = CollectConfigFromPanel(row);
            var json = JsonSerializer.Serialize(config);

            actions.Add(new LinkRuleAction
            {
                LinkRuleId = _rule.Id,
                ActionType = selectedType,
                ActionConfigJson = json,
                SortOrder = order++,
                IsEnabled = enableCb?.IsChecked == true
            });
        }
        return actions;
    }

    #endregion

    #region Save / Cancel

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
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

            var newActions = CollectActions();

            if (_isNew)
            {
                _rule.CreatedAt = DateTime.UtcNow;
                _rule.Actions = newActions;
                await _ruleService.CreateAsync(_rule);
            }
            else
            {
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
        catch (Exception ex)
        {
            MessageBox.Show($"Error saving rule: {ex.Message}\n\n{ex.InnerException?.Message}",
                "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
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
            Background = FieldBg,
            Foreground = Brushes.White,
            BorderBrush = FieldBorder,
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

    private static Button CreateRemoveButton() => new()
    {
        Content = "✕",
        Foreground = Brushes.White,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Cursor = Cursors.Hand,
        FontSize = 11,
        Padding = new Thickness(4, 2, 4, 2)
    };

    private static Dictionary<string, string> ParseConfig(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>();
        }
        catch { return new Dictionary<string, string>(); }
    }

    private static string GetVal(Dictionary<string, string> config, string key, string defaultValue)
        => config.TryGetValue(key, out var val) ? val : defaultValue;

    private static SolidColorBrush TryParseBrush(string hex)
    {
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        catch
        {
            return new SolidColorBrush(Colors.Red);
        }
    }
}
