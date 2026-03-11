using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinWork.Models;

namespace WinWork.UI.Views;

public partial class EventAutomationEditorWindow : Window
{
    private EventAutomationConfig _config;
    public EventAutomationConfig? ResultConfig { get; private set; }

    private static readonly Dictionary<EventSourceType, string> SourceTypeNames = new()
    {
        { EventSourceType.Web, "🌐 Web Event" },
        { EventSourceType.FileSystem, "📁 File System Event" },
        { EventSourceType.Time, "⏰ Time Event" },
        { EventSourceType.OS, "💻 OS Event" },
        { EventSourceType.Network, "🌍 Network Event" },
        { EventSourceType.Audio, "🎤 Audio Event" }
    };

    private static readonly Dictionary<EventActionType, string> ActionTypeNames = new()
    {
        { EventActionType.Toast, "🔔 Toast Notification" },
        { EventActionType.Email, "📧 Email Alert" },
        { EventActionType.TextToSpeech, "🗣️ Text to Speech" },
        { EventActionType.Popup, "📋 Popup Window" },
        { EventActionType.Webhook, "🔗 Webhook Call" },
        { EventActionType.AudioAlarm, "🔊 Audio Alarm" }
    };

    private int _sourceCounter = 0;

    public EventAutomationEditorWindow(EventAutomationConfig config)
    {
        InitializeComponent();
        _config = config;
        LoadConfig();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void LoadConfig()
    {
        // Load existing sources (or add one default if empty)
        if (_config.Sources.Count == 0)
            _config.Sources.Add(new EventSource { Alias = "source1", SourceType = EventSourceType.Web, WebConfig = new WebEventConfig() });

        foreach (var source in _config.Sources)
            AddSourceBlock(source);

        // Condition logic combo
        ConditionLogicCombo.Items.Clear();
        ConditionLogicCombo.Items.Add(new ComboBoxItem { Content = "AND", Tag = ConditionLogic.And });
        ConditionLogicCombo.Items.Add(new ComboBoxItem { Content = "OR", Tag = ConditionLogic.Or });
        ConditionLogicCombo.SelectedIndex = (int)_config.ConditionLogic;

        // Load existing conditions
        foreach (var cond in _config.Conditions)
            AddConditionRow(cond);

        // Load existing actions
        foreach (var action in _config.Actions)
            AddActionRow(action);
    }

    // ─── Source Blocks (multi-source) ──────────────────────────────

    private void AddSource_Click(object sender, RoutedEventArgs e)
    {
        _sourceCounter++;
        var source = new EventSource
        {
            Alias = $"source{_sourceCounter}",
            SourceType = EventSourceType.Web,
            WebConfig = new WebEventConfig()
        };
        AddSourceBlock(source);
    }

    private void AddSourceBlock(EventSource source)
    {
        _sourceCounter = Math.Max(_sourceCounter, ExtractSourceNumber(source.Alias));

        var block = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 10),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0x88, 0xCC, 0xFF)),
            BorderThickness = new Thickness(1),
            Tag = "source_block"
        };

        var outerStack = new StackPanel();

        // Header row: Alias + Source Type + Collapse + Remove
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var aliasBox = CreateTextBox(source.Alias, "source_alias");
        aliasBox.FontWeight = FontWeights.SemiBold;
        aliasBox.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(aliasBox, 0);
        headerGrid.Children.Add(aliasBox);

        var typeCombo = new ComboBox
        {
            Tag = "source_type",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 13,
            Margin = new Thickness(0, 0, 4, 0)
        };
        foreach (var kvp in SourceTypeNames)
        {
            typeCombo.Items.Add(new ComboBoxItem { Content = kvp.Value, Tag = kvp.Key });
        }
        typeCombo.SelectedIndex = (int)source.SourceType;
        Grid.SetColumn(typeCombo, 1);
        headerGrid.Children.Add(typeCombo);

        // Collapse/expand toggle
        var collapseBtn = new Button
        {
            Content = "▼",
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0xCC, 0xFF)),
            BorderThickness = new Thickness(0),
            FontSize = 12,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0)
        };
        Grid.SetColumn(collapseBtn, 2);
        headerGrid.Children.Add(collapseBtn);

        // Remove button
        var removeBtn = new Button
        {
            Content = "✕",
            Tag = block,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x66, 0x66)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0)
        };
        removeBtn.Click += RemoveRow_Click;
        Grid.SetColumn(removeBtn, 3);
        headerGrid.Children.Add(removeBtn);

        outerStack.Children.Add(headerGrid);

        // Source config panel (dynamic fields based on source type)
        var configPanel = new StackPanel { Tag = "source_config", Margin = new Thickness(0, 8, 0, 0) };
        BuildSourceConfigPanelFor(configPanel, source);
        outerStack.Children.Add(configPanel);

        // Wire up type change to rebuild config panel
        typeCombo.SelectionChanged += (s, e) =>
        {
            if (typeCombo.SelectedItem is ComboBoxItem item && item.Tag is EventSourceType st)
            {
                configPanel.Children.Clear();
                var newSource = new EventSource { SourceType = st };
                InitDefaultSourceConfig(newSource);
                BuildSourceConfigPanelFor(configPanel, newSource);
            }
        };

        // Wire up collapse toggle
        collapseBtn.Click += (s, e) =>
        {
            if (configPanel.Visibility == Visibility.Visible)
            {
                configPanel.Visibility = Visibility.Collapsed;
                collapseBtn.Content = "▶";
            }
            else
            {
                configPanel.Visibility = Visibility.Visible;
                collapseBtn.Content = "▼";
            }
        };

        block.Child = outerStack;
        SourcesPanel.Children.Add(block);
    }

    private static void InitDefaultSourceConfig(EventSource source)
    {
        switch (source.SourceType)
        {
            case EventSourceType.Web: source.WebConfig = new WebEventConfig(); break;
            case EventSourceType.FileSystem: source.FileSystemConfig = new FileSystemEventConfig(); break;
            case EventSourceType.Time: source.TimeConfig = new TimeEventConfig(); break;
            case EventSourceType.OS: source.OsConfig = new OSEventConfig(); break;
            case EventSourceType.Network: source.NetworkConfig = new NetworkEventConfig(); break;
            case EventSourceType.Audio: source.AudioConfig = new AudioEventConfig(); break;
        }
    }

    private static int ExtractSourceNumber(string alias)
    {
        var match = System.Text.RegularExpressions.Regex.Match(alias, @"(\d+)$");
        return match.Success ? int.Parse(match.Groups[1].Value) : 0;
    }

    private void BuildSourceConfigPanelFor(StackPanel panel, EventSource source)
    {
        switch (source.SourceType)
        {
            case EventSourceType.Web:
                BuildWebSourcePanel(panel, source.WebConfig ?? new WebEventConfig());
                break;
            case EventSourceType.FileSystem:
                BuildFileSystemSourcePanel(panel, source.FileSystemConfig ?? new FileSystemEventConfig());
                break;
            case EventSourceType.Time:
                BuildTimeSourcePanel(panel, source.TimeConfig ?? new TimeEventConfig());
                break;
            case EventSourceType.OS:
                BuildOSSourcePanel(panel, source.OsConfig ?? new OSEventConfig());
                break;
            case EventSourceType.Network:
                BuildNetworkSourcePanel(panel, source.NetworkConfig ?? new NetworkEventConfig());
                break;
            case EventSourceType.Audio:
                BuildAudioSourcePanel(panel, source.AudioConfig ?? new AudioEventConfig());
                break;
        }
    }

    private void BuildWebSourcePanel(StackPanel panel, WebEventConfig wc)
    {
        AddField(panel, "URL", wc.Url, "web_url");
        AddComboField(panel, "Method", new[] { "GET", "POST", "PUT", "DELETE" }, wc.Method, "web_method");
        AddField(panel, "CSS Selector (optional)", wc.CssSelector ?? "", "web_css");
        AddField(panel, "Extract JSON Field (optional)", wc.ExtractField ?? "", "web_extract");
        AddField(panel, "Headers (key:value per line)", string.Join("\n", wc.Headers.Select(h => $"{h.Key}:{h.Value}")), "web_headers", multiline: true);
        AddField(panel, "Body (for POST/PUT)", wc.Body ?? "", "web_body", multiline: true);
    }

    private void BuildFileSystemSourcePanel(StackPanel panel, FileSystemEventConfig fc)
    {
        AddFieldWithBrowse(panel, "Path", fc.Path, "fs_path", isFolder: true);
        AddField(panel, "File Filter", fc.FileFilter, "fs_filter");
        AddCheckField(panel, "Watch Subdirectories", fc.WatchSubdirectories, "fs_subdirs");
        AddCheckField(panel, "Watch Created", fc.WatchCreated, "fs_created");
        AddCheckField(panel, "Watch Modified", fc.WatchModified, "fs_modified");
        AddCheckField(panel, "Watch Deleted", fc.WatchDeleted, "fs_deleted");
        AddCheckField(panel, "Watch Renamed", fc.WatchRenamed, "fs_renamed");
        AddCheckField(panel, "Read File Content", fc.ReadContent, "fs_readcontent");
    }

    private void BuildTimeSourcePanel(StackPanel panel, TimeEventConfig tc)
    {
        AddField(panel, "Cron Expression", tc.CronExpression, "time_cron");
        AddField(panel, "Payload (optional data)", tc.Payload ?? "", "time_payload");
    }

    private void BuildOSSourcePanel(StackPanel panel, OSEventConfig oc)
    {
        AddComboField(panel, "Metric", new[] { "BatteryLevel", "CpuUsage", "MemoryUsage", "DiskSpace", "Custom" }, oc.Metric, "os_metric");
        AddField(panel, "Custom Command (if Metric=Custom)", oc.CustomCommand ?? "", "os_command");
    }

    private void BuildNetworkSourcePanel(StackPanel panel, NetworkEventConfig nc)
    {
        AddField(panel, "Host", nc.Host, "net_host");
        AddField(panel, "Port (optional)", nc.Port?.ToString() ?? "", "net_port");
        AddComboField(panel, "Check Type", new[] { "Ping", "HttpStatus", "TcpConnect" }, nc.CheckType, "net_checktype");
        AddField(panel, "Expected Status Code (for HTTP)", nc.ExpectedStatusCode?.ToString() ?? "", "net_statuscode");
    }

    private void BuildAudioSourcePanel(StackPanel panel, AudioEventConfig ac)
    {
        AddField(panel, "Device Name (leave empty for default)", ac.DeviceName ?? "", "audio_device");
        AddField(panel, "Threshold (dB)", ac.ThresholdDb.ToString(), "audio_threshold");
        AddField(panel, "Duration (ms)", ac.DurationMs.ToString(), "audio_duration");
    }

    // ─── Conditions ────────────────────────────────────────────────

    private void AddCondition_Click(object sender, RoutedEventArgs e)
    {
        AddConditionRow(new EventCondition());
    }

    private void AddConditionRow(EventCondition condition)
    {
        var row = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var fieldBox = CreateTextBox(condition.Field, "cond_field");
        fieldBox.SetValue(WatermarkService.WatermarkProperty, "Field (e.g., source1.content)");
        Grid.SetColumn(fieldBox, 0);
        fieldBox.Margin = new Thickness(0, 0, 4, 0);
        grid.Children.Add(fieldBox);

        var opCombo = new ComboBox
        {
            Tag = "cond_op",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 4, 4, 4),
            FontSize = 12,
            Margin = new Thickness(0, 0, 4, 0)
        };
        foreach (ConditionOperator op in Enum.GetValues(typeof(ConditionOperator)))
        {
            opCombo.Items.Add(new ComboBoxItem { Content = op.ToString(), Tag = op });
        }
        opCombo.SelectedIndex = (int)condition.Operator;
        Grid.SetColumn(opCombo, 1);
        grid.Children.Add(opCombo);

        var valueBox = CreateTextBox(condition.Value, "cond_value");
        valueBox.Margin = new Thickness(0, 0, 4, 0);
        Grid.SetColumn(valueBox, 2);
        grid.Children.Add(valueBox);

        var removeBtn = new Button
        {
            Content = "✕",
            Tag = row,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x66, 0x66)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0)
        };
        removeBtn.Click += RemoveRow_Click;
        Grid.SetColumn(removeBtn, 3);
        grid.Children.Add(removeBtn);

        row.Child = grid;
        ConditionsPanel.Children.Add(row);
    }

    // ─── Actions ───────────────────────────────────────────────────

    private void AddAction_Click(object sender, RoutedEventArgs e)
    {
        AddActionRow(new EventAction());
    }

    private void AddActionRow(EventAction action)
    {
        var row = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 6),
            Tag = "action_row"
        };

        var stack = new StackPanel();

        // Action type + remove header
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var typeCombo = new ComboBox
        {
            Tag = "action_type",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 13,
            Margin = new Thickness(0, 0, 4, 8)
        };
        foreach (var kvp in ActionTypeNames)
        {
            typeCombo.Items.Add(new ComboBoxItem { Content = kvp.Value, Tag = kvp.Key });
        }
        typeCombo.SelectedIndex = (int)action.Type;
        typeCombo.SelectionChanged += ActionType_SelectionChanged;
        Grid.SetColumn(typeCombo, 0);
        header.Children.Add(typeCombo);

        var removeBtn = new Button
        {
            Content = "✕",
            Tag = row,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x66, 0x66)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0, 4, 0)
        };
        removeBtn.Click += RemoveRow_Click;
        Grid.SetColumn(removeBtn, 1);
        header.Children.Add(removeBtn);

        stack.Children.Add(header);

        // Config panel for action-specific fields
        var configPanel = new StackPanel { Tag = "action_config" };
        stack.Children.Add(configPanel);

        row.Child = stack;
        ActionsPanel.Children.Add(row);

        // Build config fields
        BuildActionConfigPanel(configPanel, action.Type, action.Config);
    }

    private void ActionType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo && combo.SelectedItem is ComboBoxItem item && item.Tag is EventActionType actionType)
        {
            // Find parent stack and config panel
            var parent = combo.Parent as Grid;
            var stack = parent?.Parent as StackPanel;
            var configPanel = stack?.Children.OfType<StackPanel>().FirstOrDefault(p => p.Tag as string == "action_config");
            if (configPanel != null)
            {
                BuildActionConfigPanel(configPanel, actionType, new Dictionary<string, string>());
            }
        }
    }

    private void BuildActionConfigPanel(StackPanel panel, EventActionType actionType, Dictionary<string, string> config)
    {
        panel.Children.Clear();
        switch (actionType)
        {
            case EventActionType.Toast:
                AddField(panel, "Title", config.GetValueOrDefault("title", ""), "act_title");
                AddField(panel, "Message", config.GetValueOrDefault("message", ""), "act_message");
                break;
            case EventActionType.Email:
                AddField(panel, "SMTP Host", config.GetValueOrDefault("smtpHost", ""), "act_smtpHost");
                AddField(panel, "SMTP Port", config.GetValueOrDefault("smtpPort", "587"), "act_smtpPort");
                AddField(panel, "From", config.GetValueOrDefault("from", ""), "act_from");
                AddField(panel, "To", config.GetValueOrDefault("to", ""), "act_to");
                AddField(panel, "Subject", config.GetValueOrDefault("subject", ""), "act_subject");
                AddField(panel, "Body", config.GetValueOrDefault("body", ""), "act_body", multiline: true);
                AddField(panel, "Username", config.GetValueOrDefault("username", ""), "act_username");
                AddPasswordField(panel, "Password", config.GetValueOrDefault("password", ""), "act_password");
                break;
            case EventActionType.TextToSpeech:
                AddField(panel, "Text", config.GetValueOrDefault("text", ""), "act_text");
                break;
            case EventActionType.Popup:
                AddField(panel, "Title", config.GetValueOrDefault("title", ""), "act_title");
                AddField(panel, "Message", config.GetValueOrDefault("message", ""), "act_message", multiline: true);
                break;
            case EventActionType.Webhook:
                AddField(panel, "URL", config.GetValueOrDefault("url", ""), "act_url");
                AddComboField(panel, "Method", new[] { "GET", "POST", "PUT", "DELETE" }, config.GetValueOrDefault("method", "POST"), "act_method");
                AddField(panel, "Body", config.GetValueOrDefault("body", ""), "act_body", multiline: true);
                break;
            case EventActionType.AudioAlarm:
                AddFieldWithBrowse(panel, "Audio File", config.GetValueOrDefault("filePath", ""), "act_filePath", isFolder: false);
                break;
        }
    }

    // ─── Collect & Save ────────────────────────────────────────────

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var config = new EventAutomationConfig();

            // Collect sources from SourcesPanel
            foreach (var child in SourcesPanel.Children)
            {
                if (child is Border border && border.Tag as string == "source_block" && border.Child is StackPanel outerStack)
                {
                    var headerGrid = outerStack.Children.OfType<Grid>().FirstOrDefault();
                    var configPanel = outerStack.Children.OfType<StackPanel>().FirstOrDefault(p => p.Tag as string == "source_config");

                    if (headerGrid == null) continue;

                    var aliasBox = headerGrid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "source_alias");
                    var typeCombo = headerGrid.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "source_type");

                    var alias = aliasBox?.Text.Trim() ?? "source";
                    var sourceType = EventSourceType.Web;
                    if (typeCombo?.SelectedItem is ComboBoxItem typeItem && typeItem.Tag is EventSourceType st)
                        sourceType = st;

                    var eventSource = new EventSource { Alias = alias, SourceType = sourceType };
                    if (configPanel != null)
                        CollectSourceConfigFromPanel(eventSource, configPanel);

                    config.Sources.Add(eventSource);
                }
            }

            // Collect condition logic
            if (ConditionLogicCombo.SelectedItem is ComboBoxItem logicItem && logicItem.Tag is ConditionLogic logic)
                config.ConditionLogic = logic;

            // Collect conditions
            foreach (var child in ConditionsPanel.Children)
            {
                if (child is Border border && border.Child is Grid grid)
                {
                    var fieldBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_field");
                    var opCombo = grid.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "cond_op");
                    var valueBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_value");

                    if (fieldBox != null && opCombo != null && valueBox != null)
                    {
                        var op = ConditionOperator.Contains;
                        if (opCombo.SelectedItem is ComboBoxItem opItem && opItem.Tag is ConditionOperator selectedOp)
                            op = selectedOp;

                        config.Conditions.Add(new EventCondition
                        {
                            Field = fieldBox.Text.Trim(),
                            Operator = op,
                            Value = valueBox.Text.Trim()
                        });
                    }
                }
            }

            // Collect actions
            foreach (var child in ActionsPanel.Children)
            {
                if (child is Border border && border.Child is StackPanel stack)
                {
                    var headerGrid = stack.Children.OfType<Grid>().FirstOrDefault();
                    var configPanel = stack.Children.OfType<StackPanel>().FirstOrDefault(p => p.Tag as string == "action_config");

                    if (headerGrid != null)
                    {
                        var typeCombo = headerGrid.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "action_type");
                        var actionType = EventActionType.Toast;
                        if (typeCombo?.SelectedItem is ComboBoxItem typeItem && typeItem.Tag is EventActionType at)
                            actionType = at;

                        var actionConfig = new Dictionary<string, string>();
                        if (configPanel != null)
                            CollectFieldValues(configPanel, actionConfig);

                        config.Actions.Add(new EventAction
                        {
                            Type = actionType,
                            Config = actionConfig
                        });
                    }
                }
            }

            ResultConfig = config;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error saving configuration: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CollectSourceConfigFromPanel(EventSource source, StackPanel panel)
    {
        var fields = new Dictionary<string, string>();
        CollectFieldValues(panel, fields);

        switch (source.SourceType)
        {
            case EventSourceType.Web:
                source.WebConfig = new WebEventConfig
                {
                    Url = fields.GetValueOrDefault("web_url", ""),
                    Method = fields.GetValueOrDefault("web_method", "GET"),
                    CssSelector = NullIfEmpty(fields.GetValueOrDefault("web_css", "")),
                    ExtractField = NullIfEmpty(fields.GetValueOrDefault("web_extract", "")),
                    Body = NullIfEmpty(fields.GetValueOrDefault("web_body", ""))
                };
                var headersStr = fields.GetValueOrDefault("web_headers", "");
                if (!string.IsNullOrWhiteSpace(headersStr))
                {
                    foreach (var line in headersStr.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var idx = line.IndexOf(':');
                        if (idx > 0)
                            source.WebConfig.Headers[line[..idx].Trim()] = line[(idx + 1)..].Trim();
                    }
                }
                break;
            case EventSourceType.FileSystem:
                source.FileSystemConfig = new FileSystemEventConfig
                {
                    Path = fields.GetValueOrDefault("fs_path", ""),
                    FileFilter = fields.GetValueOrDefault("fs_filter", "*.*"),
                    WatchSubdirectories = GetCheckValue(panel, "fs_subdirs"),
                    WatchCreated = GetCheckValue(panel, "fs_created"),
                    WatchModified = GetCheckValue(panel, "fs_modified"),
                    WatchDeleted = GetCheckValue(panel, "fs_deleted"),
                    WatchRenamed = GetCheckValue(panel, "fs_renamed"),
                    ReadContent = GetCheckValue(panel, "fs_readcontent")
                };
                break;
            case EventSourceType.Time:
                source.TimeConfig = new TimeEventConfig
                {
                    CronExpression = fields.GetValueOrDefault("time_cron", "0 * * * *"),
                    Payload = NullIfEmpty(fields.GetValueOrDefault("time_payload", ""))
                };
                break;
            case EventSourceType.OS:
                source.OsConfig = new OSEventConfig
                {
                    Metric = fields.GetValueOrDefault("os_metric", "BatteryLevel"),
                    CustomCommand = NullIfEmpty(fields.GetValueOrDefault("os_command", ""))
                };
                break;
            case EventSourceType.Network:
                source.NetworkConfig = new NetworkEventConfig
                {
                    Host = fields.GetValueOrDefault("net_host", ""),
                    Port = int.TryParse(fields.GetValueOrDefault("net_port", ""), out var port) ? port : null,
                    CheckType = fields.GetValueOrDefault("net_checktype", "Ping"),
                    ExpectedStatusCode = int.TryParse(fields.GetValueOrDefault("net_statuscode", ""), out var sc) ? sc : null
                };
                break;
            case EventSourceType.Audio:
                source.AudioConfig = new AudioEventConfig
                {
                    DeviceName = NullIfEmpty(fields.GetValueOrDefault("audio_device", "")),
                    ThresholdDb = double.TryParse(fields.GetValueOrDefault("audio_threshold", "-30"), out var th) ? th : -30.0,
                    DurationMs = int.TryParse(fields.GetValueOrDefault("audio_duration", "1000"), out var dur) ? dur : 1000
                };
                break;
        }
    }

    private bool GetCheckValue(Panel panel, string tag)
    {
        return FindCheckBox(panel, tag)?.IsChecked == true;
    }

    private CheckBox? FindCheckBox(Panel panel, string tag)
    {
        foreach (var child in panel.Children)
        {
            if (child is CheckBox cb && cb.Tag as string == tag) return cb;
            if (child is Panel p)
            {
                var found = FindCheckBox(p, tag);
                if (found != null) return found;
            }
        }
        return null;
    }

    private void CollectFieldValues(Panel panel, Dictionary<string, string> values)
    {
        foreach (var child in panel.Children)
        {
            if (child is TextBox tb && tb.Tag is string tag && tag.StartsWith("act_") || child is TextBox tb2 && tb2.Tag is string tag2 && tag2.StartsWith("web_") || child is TextBox tb3 && tb3.Tag is string tag3 && (tag3.StartsWith("fs_") || tag3.StartsWith("time_") || tag3.StartsWith("os_") || tag3.StartsWith("net_") || tag3.StartsWith("audio_")))
            {
                var textBox = (TextBox)child;
                values[textBox.Tag as string ?? ""] = textBox.Text;
            }
            else if (child is PasswordBox pb && pb.Tag is string pTag)
            {
                values[pTag] = pb.Password;
            }
            else if (child is ComboBox combo && combo.Tag is string cTag && !cTag.StartsWith("cond_") && cTag != "action_type")
            {
                if (combo.SelectedItem is ComboBoxItem item)
                    values[cTag] = item.Content?.ToString() ?? "";
                else if (combo.SelectedItem is string s)
                    values[cTag] = s;
            }
            else if (child is Panel p)
            {
                CollectFieldValues(p, values);
            }
            else if (child is Border b && b.Child is Panel bp)
            {
                CollectFieldValues(bp, values);
            }
        }
    }

    // ─── UI Helpers ────────────────────────────────────────────────

    private void RemoveRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Border row)
        {
            if (row.Parent is Panel panel)
                panel.Children.Remove(row);
        }
    }

    private TextBox CreateTextBox(string value, string tag, bool multiline = false)
    {
        var tb = new TextBox
        {
            Text = value,
            Tag = tag,
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 13,
            CaretBrush = Brushes.White
        };
        if (multiline)
        {
            tb.AcceptsReturn = true;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.MinHeight = 60;
            tb.MaxHeight = 120;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        return tb;
    }

    private void AddField(Panel parent, string label, string value, string tag, bool multiline = false)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        });
        var tb = CreateTextBox(value, tag, multiline);
        tb.Margin = new Thickness(0, 0, 0, 8);
        parent.Children.Add(tb);
    }

    private void AddPasswordField(Panel parent, string label, string value, string tag)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        });
        var pb = new PasswordBox
        {
            Password = value,
            Tag = tag,
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 8)
        };
        parent.Children.Add(pb);
    }

    private void AddComboField(Panel parent, string label, string[] options, string selectedValue, string tag)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        });
        var combo = new ComboBox
        {
            Tag = tag,
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 8)
        };
        int selectedIdx = 0;
        for (int i = 0; i < options.Length; i++)
        {
            combo.Items.Add(new ComboBoxItem { Content = options[i] });
            if (string.Equals(options[i], selectedValue, StringComparison.OrdinalIgnoreCase))
                selectedIdx = i;
        }
        combo.SelectedIndex = selectedIdx;
        parent.Children.Add(combo);
    }

    private void AddCheckField(Panel parent, string label, bool isChecked, string tag)
    {
        var cb = new CheckBox
        {
            Content = new TextBlock { Text = label, Foreground = Brushes.White },
            IsChecked = isChecked,
            Tag = tag,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 6),
            FontSize = 13
        };
        parent.Children.Add(cb);
    }

    private void AddFieldWithBrowse(Panel parent, string label, string value, string tag, bool isFolder)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

        var tb = CreateTextBox(value, tag);
        tb.Margin = new Thickness(0, 0, 4, 8);
        Grid.SetColumn(tb, 0);
        grid.Children.Add(tb);

        var browseBtn = new Button
        {
            Content = "Browse…",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 12,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 0, 8),
            Tag = tb
        };
        browseBtn.Click += (s, e) =>
        {
            if (isFolder)
            {
                try
                {
                    using var dialog = new Microsoft.WindowsAPICodePack.Dialogs.CommonOpenFileDialog
                    {
                        Title = "Select Folder",
                        IsFolderPicker = true
                    };
                    if (dialog.ShowDialog() == Microsoft.WindowsAPICodePack.Dialogs.CommonFileDialogResult.Ok)
                        tb.Text = dialog.FileName;
                }
                catch { }
            }
            else
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Select File",
                    Filter = "All Files (*.*)|*.*"
                };
                if (dialog.ShowDialog() == true)
                    tb.Text = dialog.FileName;
            }
        };
        Grid.SetColumn(browseBtn, 1);
        grid.Children.Add(browseBtn);

        parent.Children.Add(grid);
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>
    /// Placeholder watermark attached property for TextBox
    /// </summary>
    private static class WatermarkService
    {
        public static readonly DependencyProperty WatermarkProperty =
            DependencyProperty.RegisterAttached("Watermark", typeof(string), typeof(WatermarkService),
                new PropertyMetadata(string.Empty));
    }
}
