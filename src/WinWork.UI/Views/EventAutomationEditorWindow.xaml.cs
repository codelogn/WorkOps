using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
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

        // Group logic combo (between groups)
        GroupLogicCombo.Items.Clear();
        GroupLogicCombo.Items.Add(new ComboBoxItem { Content = "AND", Tag = ConditionLogic.And });
        GroupLogicCombo.Items.Add(new ComboBoxItem { Content = "OR", Tag = ConditionLogic.Or });
        GroupLogicCombo.SelectedIndex = (int)_config.GroupLogic;

        // Load existing condition groups (or migrate flat conditions)
        if (_config.ConditionGroups.Count > 0)
        {
            foreach (var group in _config.ConditionGroups)
                AddConditionGroupBlock(group);
        }
        else if (_config.Conditions.Count > 0)
        {
            // Migrate legacy flat conditions into one group
            var legacyGroup = new ConditionGroup { Logic = _config.ConditionLogic };
            legacyGroup.Conditions.AddRange(_config.Conditions);
            AddConditionGroupBlock(legacyGroup);
        }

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
        AddField(panel, "Headers (key:value per line)", string.Join("\n", wc.Headers.Select(h => $"{h.Key}:{h.Value}")), "web_headers", multiline: true);
        AddField(panel, "Body (for POST/PUT)", wc.Body ?? "", "web_body", multiline: true);

        // Test Source button
        var testSourceBtn = new Button
        {
            Content = "🧪 Test Source",
            Background = new SolidColorBrush(Color.FromRgb(0x0, 0x78, 0xD4)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 12,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 4, 0, 8),
            Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        testSourceBtn.Click += async (s, e) =>
        {
            var fields = new Dictionary<string, string>();
            CollectFieldValues(panel, fields);
            var url = fields.GetValueOrDefault("web_url", "");
            if (string.IsNullOrWhiteSpace(url))
            {
                MessageBox.Show("Please enter a URL first.", "Test Source", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                MessageBox.Show("Invalid URL. Must be http or https.", "Test Source", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var btn = (Button)s;
            var orig = btn.Content;
            btn.Content = "⏳ Testing...";
            btn.IsEnabled = false;
            try
            {
                var wc2 = new WebEventConfig
                {
                    Url = url,
                    Method = fields.GetValueOrDefault("web_method", "GET"),
                    Body = NullIfEmpty(fields.GetValueOrDefault("web_body", ""))
                };
                var headersStr = fields.GetValueOrDefault("web_headers", "");
                if (!string.IsNullOrWhiteSpace(headersStr))
                {
                    foreach (var line in headersStr.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var idx = line.IndexOf(':');
                        if (idx > 0)
                            wc2.Headers[line[..idx].Trim()] = line[(idx + 1)..].Trim();
                    }
                }
                var source = new EventSource { Alias = "test", SourceType = EventSourceType.Web, WebConfig = wc2 };
                var evaluator = new WinWork.Core.Services.EventAutomationEvaluator(null);
                var data = await evaluator.TestSourceAsync(source);
                ShowTestResultsInWebView("Source Test Results", data);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Test error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                btn.Content = orig;
                btn.IsEnabled = true;
            }
        };
        panel.Children.Add(testSourceBtn);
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

    // ─── Conditions (Grouped) ─────────────────────────────────────

    private void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        AddConditionGroupBlock(new ConditionGroup { Logic = ConditionLogic.Or });
    }

    private void AddConditionGroupBlock(ConditionGroup group)
    {
        var groupBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(8),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Tag = "condition_group"
        };

        var groupStack = new StackPanel();

        // Group header: logic combo + remove button
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var groupLabel = new TextBlock
        {
            Text = "Group Logic: ",
            Foreground = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        Grid.SetColumn(groupLabel, 0);
        headerGrid.Children.Add(groupLabel);

        var logicCombo = new ComboBox
        {
            Tag = "group_logic",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 12,
            Width = 70
        };
        logicCombo.Items.Add(new ComboBoxItem { Content = "AND", Tag = ConditionLogic.And });
        logicCombo.Items.Add(new ComboBoxItem { Content = "OR", Tag = ConditionLogic.Or });
        logicCombo.SelectedIndex = (int)group.Logic;
        Grid.SetColumn(logicCombo, 1);
        headerGrid.Children.Add(logicCombo);

        var removeGroupBtn = new Button
        {
            Content = "✕ Remove Group",
            Tag = groupBorder,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x66, 0x66)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 11,
            Cursor = Cursors.Hand,
            Padding = new Thickness(4, 0, 4, 0)
        };
        removeGroupBtn.Click += (s, e) =>
        {
            if (groupBorder.Parent is Panel parent)
                parent.Children.Remove(groupBorder);
        };
        Grid.SetColumn(removeGroupBtn, 3);
        headerGrid.Children.Add(removeGroupBtn);

        groupStack.Children.Add(headerGrid);

        // Conditions list inside group
        var conditionsPanel = new StackPanel { Tag = "group_conditions", Margin = new Thickness(0, 6, 0, 4) };
        groupStack.Children.Add(conditionsPanel);

        // Add existing conditions
        foreach (var cond in group.Conditions)
            AddConditionRowToGroup(conditionsPanel, cond);

        // Add Condition button
        var addCondBtn = new Button
        {
            Content = "+ Add Condition",
            Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0xCC, 0xFF)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 11,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(0, 2, 0, 2)
        };
        addCondBtn.Click += (s, e) => AddConditionRowToGroup(conditionsPanel, new EventCondition());
        groupStack.Children.Add(addCondBtn);

        groupBorder.Child = groupStack;
        ConditionGroupsPanel.Children.Add(groupBorder);
    }

    private List<string> GetSourceAliases()
    {
        var aliases = new List<string>();
        foreach (var child in SourcesPanel.Children)
        {
            if (child is Border border && border.Tag as string == "source_block" && border.Child is StackPanel outerStack)
            {
                var headerGrid = outerStack.Children.OfType<Grid>().FirstOrDefault();
                var aliasBox = headerGrid?.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "source_alias");
                if (aliasBox != null && !string.IsNullOrWhiteSpace(aliasBox.Text))
                    aliases.Add(aliasBox.Text.Trim());
            }
        }
        return aliases;
    }

    private string? GetSourceUrl(string alias)
    {
        foreach (var child in SourcesPanel.Children)
        {
            if (child is Border border && border.Tag as string == "source_block" && border.Child is StackPanel outerStack)
            {
                var headerGrid = outerStack.Children.OfType<Grid>().FirstOrDefault();
                var aliasBox = headerGrid?.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "source_alias");
                if (aliasBox != null && aliasBox.Text.Trim() == alias)
                {
                    var configPanel = outerStack.Children.OfType<StackPanel>().FirstOrDefault(p => p.Tag as string == "source_config");
                    if (configPanel != null)
                    {
                        var fields = new Dictionary<string, string>();
                        CollectFieldValues(configPanel, fields);
                        return fields.GetValueOrDefault("web_url");
                    }
                }
            }
        }
        return null;
    }

    private EventSourceType? GetSourceType(string alias)
    {
        foreach (var child in SourcesPanel.Children)
        {
            if (child is Border border && border.Tag as string == "source_block" && border.Child is StackPanel outerStack)
            {
                var headerGrid = outerStack.Children.OfType<Grid>().FirstOrDefault();
                var aliasBox = headerGrid?.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "source_alias");
                if (aliasBox != null && aliasBox.Text.Trim() == alias)
                {
                    var typeCombo = headerGrid?.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "source_type");
                    if (typeCombo?.SelectedItem is ComboBoxItem typeItem && typeItem.Tag is EventSourceType st)
                        return st;
                }
            }
        }
        return null;
    }

    private async Task<string> DetectContentTypeAsync(string url)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var response = await client.GetAsync(url);
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";

            if (mediaType.Contains("json")) return "json";
            if (mediaType.Contains("xml") && !mediaType.Contains("html")) return "xml";
            if (mediaType.Contains("html")) return "html";

            // Content-sniffing fallback
            var content = await response.Content.ReadAsStringAsync();
            var trimmed = content.TrimStart();
            if (trimmed.StartsWith("{") || trimmed.StartsWith("[")) return "json";
            if (trimmed.StartsWith("<?xml") || (trimmed.StartsWith("<") && !trimmed.StartsWith("<!DOCTYPE") && !trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase)))
                return "xml";
        }
        catch { }
        return "html"; // default
    }

    private void AddConditionRowToGroup(StackPanel conditionsPanel, EventCondition condition)
    {
        var row = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var grid = new Grid();
        // Source dropdown | Element display | Load button | Operator | Value | Remove
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) }); // source alias
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // element display
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) }); // Load btn
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) }); // operator
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // value
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); // remove

        // Source alias combo
        var sourceCombo = new ComboBox
        {
            Tag = "cond_source",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 11,
            Margin = new Thickness(0, 0, 4, 0),
            IsEditable = true
        };
        var aliases = GetSourceAliases();
        foreach (var a in aliases)
            sourceCombo.Items.Add(a);
        if (!string.IsNullOrEmpty(condition.SourceAlias))
            sourceCombo.Text = condition.SourceAlias;
        else if (aliases.Count > 0)
            sourceCombo.SelectedIndex = 0;
        Grid.SetColumn(sourceCombo, 0);
        grid.Children.Add(sourceCombo);

        // Element display (editable - shows tag/jsonpath/xpath, user can also type directly)
        var elementDisplay = new TextBox
        {
            Tag = "cond_element",
            Background = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x26)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3E, 0x3E, 0x42)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 11,
            Margin = new Thickness(0, 0, 4, 0),
            ToolTip = "HTML: <tag attr=\"val\">  |  JSON: path.to.field  |  XPath: /root/element"
        };
        if (!string.IsNullOrEmpty(condition.JsonPath))
        {
            elementDisplay.Text = condition.JsonPath;
        }
        else if (!string.IsNullOrEmpty(condition.XmlPath))
        {
            elementDisplay.Text = condition.XmlPath;
        }
        else if (!string.IsNullOrEmpty(condition.HtmlTag))
        {
            var display = $"<{condition.HtmlTag}>";
            if (!string.IsNullOrEmpty(condition.HtmlAttribute))
                display += $" {condition.HtmlAttribute}=\"{condition.HtmlAttributeValue}\"";
            elementDisplay.Text = display;
        }
        Grid.SetColumn(elementDisplay, 1);
        grid.Children.Add(elementDisplay);

        // Hidden fields for tag/attr/attrval and json/xml paths
        var hiddenTag = new TextBox { Tag = "cond_htmltag", Text = condition.HtmlTag ?? "", Visibility = Visibility.Collapsed };
        var hiddenAttr = new TextBox { Tag = "cond_htmlattr", Text = condition.HtmlAttribute ?? "", Visibility = Visibility.Collapsed };
        var hiddenAttrVal = new TextBox { Tag = "cond_htmlattrval", Text = condition.HtmlAttributeValue ?? "", Visibility = Visibility.Collapsed };
        var hiddenJsonPath = new TextBox { Tag = "cond_jsonpath", Text = condition.JsonPath ?? "", Visibility = Visibility.Collapsed };
        var hiddenXmlPath = new TextBox { Tag = "cond_xpath", Text = condition.XmlPath ?? "", Visibility = Visibility.Collapsed };
        grid.Children.Add(hiddenTag);
        grid.Children.Add(hiddenAttr);
        grid.Children.Add(hiddenAttrVal);
        grid.Children.Add(hiddenJsonPath);
        grid.Children.Add(hiddenXmlPath);

        // Load button
        var loadBtn = new Button
        {
            Content = "Load & Select",
            Background = new SolidColorBrush(Color.FromRgb(0x0, 0x78, 0xD4)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 11,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 4, 0),
            Padding = new Thickness(4, 2, 4, 2)
        };
        loadBtn.Click += async (s, e) =>
        {
            var selectedAlias = sourceCombo.Text?.Trim();
            if (string.IsNullOrWhiteSpace(selectedAlias)) return;

            var sourceType = GetSourceType(selectedAlias);
            if (sourceType != EventSourceType.Web) return;

            var url = GetSourceUrl(selectedAlias);
            if (string.IsNullOrWhiteSpace(url)) return;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https")) return;

            // Auto-detect content type from response
            var contentType = await DetectContentTypeAsync(url);

            if (contentType == "json")
            {
                var picker = new JsonPathPickerWindow(url) { Owner = this };
                if (picker.ShowDialog() == true && !string.IsNullOrEmpty(picker.SelectedJsonPath))
                {
                    hiddenJsonPath.Text = picker.SelectedJsonPath;
                    hiddenXmlPath.Text = "";
                    hiddenTag.Text = "";
                    hiddenAttr.Text = "";
                    hiddenAttrVal.Text = "";
                    elementDisplay.Text = picker.SelectedJsonPath;
                }
            }
            else if (contentType == "xml")
            {
                var picker = new XmlPathPickerWindow(url) { Owner = this };
                if (picker.ShowDialog() == true && !string.IsNullOrEmpty(picker.SelectedXPath))
                {
                    hiddenXmlPath.Text = picker.SelectedXPath;
                    hiddenJsonPath.Text = "";
                    hiddenTag.Text = "";
                    hiddenAttr.Text = "";
                    hiddenAttrVal.Text = "";
                    elementDisplay.Text = picker.SelectedXPath;
                }
            }
            else
            {
                // HTML (default)
                var picker = new HtmlSelectorPickerWindow(url) { Owner = this };
                if (picker.ShowDialog() == true)
                {
                    hiddenTag.Text = picker.SelectedTag ?? "";
                    hiddenAttr.Text = picker.SelectedAttribute ?? "";
                    hiddenAttrVal.Text = picker.SelectedAttributeValue ?? "";
                    hiddenJsonPath.Text = "";
                    hiddenXmlPath.Text = "";

                    var display = $"<{picker.SelectedTag}>";
                    if (!string.IsNullOrEmpty(picker.SelectedAttribute))
                        display += $" {picker.SelectedAttribute}=\"{picker.SelectedAttributeValue}\"";
                    elementDisplay.Text = display;
                }
            }
        };
        Grid.SetColumn(loadBtn, 2);
        grid.Children.Add(loadBtn);

        // Operator combo
        var opCombo = new ComboBox
        {
            Tag = "cond_op",
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 11,
            Margin = new Thickness(0, 0, 4, 0)
        };
        foreach (ConditionOperator op in Enum.GetValues(typeof(ConditionOperator)))
        {
            opCombo.Items.Add(new ComboBoxItem { Content = op.ToString(), Tag = op });
        }
        opCombo.SelectedIndex = (int)condition.Operator;
        Grid.SetColumn(opCombo, 3);
        grid.Children.Add(opCombo);

        // Value field
        var valueBox = CreateTextBox(condition.Value, "cond_value");
        valueBox.Margin = new Thickness(0, 0, 4, 0);
        valueBox.FontSize = 11;
        Grid.SetColumn(valueBox, 4);
        grid.Children.Add(valueBox);

        // Remove button
        var removeBtn = new Button
        {
            Content = "✕",
            Tag = row,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x66, 0x66)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 13,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2, 0, 2, 0)
        };
        removeBtn.Click += RemoveRow_Click;
        Grid.SetColumn(removeBtn, 5);
        grid.Children.Add(removeBtn);

        row.Child = grid;
        conditionsPanel.Children.Add(row);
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
            var config = BuildConfigFromUI();

            // Validate sources
            var errors = new List<string>();
            foreach (var source in config.Sources)
            {
                if (string.IsNullOrWhiteSpace(source.Alias))
                    errors.Add("A source is missing an alias.");
                if (source.SourceType == EventSourceType.Web && string.IsNullOrWhiteSpace(source.WebConfig?.Url))
                    errors.Add($"Source '{source.Alias}': Web source requires a URL.");
                if (source.SourceType == EventSourceType.FileSystem && string.IsNullOrWhiteSpace(source.FileSystemConfig?.Path))
                    errors.Add($"Source '{source.Alias}': FileSystem source requires a path.");
                if (source.SourceType == EventSourceType.Network && string.IsNullOrWhiteSpace(source.NetworkConfig?.Host))
                    errors.Add($"Source '{source.Alias}': Network source requires a host.");
            }

            // Validate condition source references
            var sourceAliases = new HashSet<string>(config.Sources.Select(s => s.Alias), StringComparer.OrdinalIgnoreCase);
            foreach (var group in config.ConditionGroups)
            {
                foreach (var cond in group.Conditions)
                {
                    if (!string.IsNullOrWhiteSpace(cond.SourceAlias) && !sourceAliases.Contains(cond.SourceAlias))
                        errors.Add($"Condition references unknown source '{cond.SourceAlias}'.");
                }
            }

            if (errors.Count > 0)
            {
                MessageBox.Show(string.Join("\n", errors), "Validation Errors",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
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

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var config = BuildConfigFromUI();
            if (config.Sources.Count == 0)
            {
                MessageBox.Show("No sources configured to test.", "Test", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var testBtn = sender as Button;
            var originalContent = testBtn?.Content;
            if (testBtn != null) { testBtn.Content = "⏳ Testing..."; testBtn.IsEnabled = false; }

            try
            {
                var evaluator = new WinWork.Core.Services.EventAutomationEvaluator(null);
                var result = await evaluator.TestConfigAsync(config);

                var data = new Dictionary<string, string>();
                data["__overall__"] = result.OverallResult ? "PASS" : "FAIL";
                foreach (var detail in result.ConditionDetails)
                    data[$"condition_{result.ConditionDetails.IndexOf(detail) + 1}"] = detail;
                var dataEntries = result.FetchedData
                    .Where(k => !k.Key.Contains("_rawContent"))
                    .ToList();
                foreach (var kvp in dataEntries)
                    data[kvp.Key] = kvp.Value.Length > 500 ? kvp.Value[..500] + "..." : kvp.Value;
                ShowTestResultsInWebView("Test Rules Results", data, result.OverallResult);
            }
            finally
            {
                if (testBtn != null) { testBtn.Content = originalContent; testBtn.IsEnabled = true; }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Test error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private EventAutomationConfig BuildConfigFromUI()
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

            // Collect group logic (between groups)
            if (GroupLogicCombo.SelectedItem is ComboBoxItem logicItem && logicItem.Tag is ConditionLogic logic)
                config.GroupLogic = logic;

            // Collect condition groups
            foreach (var child in ConditionGroupsPanel.Children)
            {
                if (child is Border groupBorder && groupBorder.Tag as string == "condition_group" && groupBorder.Child is StackPanel groupStack)
                {
                    var group = new ConditionGroup();

                    // Get group inner logic
                    var headerGrid = groupStack.Children.OfType<Grid>().FirstOrDefault();
                    var groupLogicCombo = headerGrid?.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "group_logic");
                    if (groupLogicCombo?.SelectedItem is ComboBoxItem gli && gli.Tag is ConditionLogic gl)
                        group.Logic = gl;

                    // Get conditions from group
                    var condPanel = groupStack.Children.OfType<StackPanel>().FirstOrDefault(p => p.Tag as string == "group_conditions");
                    if (condPanel != null)
                    {
                        foreach (var condChild in condPanel.Children)
                        {
                            if (condChild is Border condBorder && condBorder.Child is Grid grid)
                            {
                                var sourceCombo = grid.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "cond_source");
                                var opCombo = grid.Children.OfType<ComboBox>().FirstOrDefault(c => c.Tag as string == "cond_op");
                                var valueBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_value");
                                var htmlTag = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_htmltag");
                                var htmlAttr = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_htmlattr");
                                var htmlAttrVal = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_htmlattrval");
                                var jsonPathBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_jsonpath");
                                var xpathBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_xpath");
                                var elementBox = grid.Children.OfType<TextBox>().FirstOrDefault(t => t.Tag as string == "cond_element");

                                var op = ConditionOperator.Contains;
                                if (opCombo?.SelectedItem is ComboBoxItem opItem && opItem.Tag is ConditionOperator selectedOp)
                                    op = selectedOp;

                                // If user typed directly into element display, auto-detect what it is
                                var elementText = elementBox?.Text?.Trim() ?? "";
                                var jsonPath = jsonPathBox?.Text?.Trim() ?? "";
                                var xpath = xpathBox?.Text?.Trim() ?? "";
                                var htmlTagVal = htmlTag?.Text?.Trim() ?? "";

                                // If hidden fields are empty but user typed something, try to classify
                                if (string.IsNullOrEmpty(jsonPath) && string.IsNullOrEmpty(xpath) && string.IsNullOrEmpty(htmlTagVal) && !string.IsNullOrEmpty(elementText))
                                {
                                    if (elementText.StartsWith("/") || elementText.StartsWith("//"))
                                        xpath = elementText;
                                    else if (elementText.StartsWith("<"))
                                    {
                                        // HTML tag like "<div>" or "<div class=\"x\">"
                                        var tagMatch = System.Text.RegularExpressions.Regex.Match(elementText, @"<(\w+)");
                                        if (tagMatch.Success)
                                            htmlTagVal = tagMatch.Groups[1].Value;
                                    }
                                    else
                                        jsonPath = elementText; // treat as JSON path
                                }

                                var cond = new EventCondition
                                {
                                    SourceAlias = sourceCombo?.Text?.Trim() ?? "",
                                    HtmlTag = !string.IsNullOrEmpty(htmlTagVal) ? htmlTagVal : htmlTag?.Text?.Trim(),
                                    HtmlAttribute = htmlAttr?.Text?.Trim(),
                                    HtmlAttributeValue = htmlAttrVal?.Text?.Trim(),
                                    JsonPath = !string.IsNullOrEmpty(jsonPath) ? jsonPath : null,
                                    XmlPath = !string.IsNullOrEmpty(xpath) ? xpath : null,
                                    Operator = op,
                                    Value = valueBox?.Text?.Trim() ?? ""
                                };

                                // Build the Field from source alias + element/path info
                                if (!string.IsNullOrEmpty(cond.JsonPath) || !string.IsNullOrEmpty(cond.XmlPath) || !string.IsNullOrEmpty(cond.HtmlTag))
                                    cond.Field = $"{cond.SourceAlias}.selectedText";
                                else
                                    cond.Field = $"{cond.SourceAlias}.content";

                                group.Conditions.Add(cond);
                            }
                        }
                    }

                    if (group.Conditions.Count > 0)
                        config.ConditionGroups.Add(group);
                }
            }

            // Also populate legacy flat Conditions for backward compat
            config.ConditionLogic = config.GroupLogic;
            foreach (var g in config.ConditionGroups)
                config.Conditions.AddRange(g.Conditions);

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

            return config;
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

    private void SetFieldValue(Panel panel, string tag, string value)
    {
        foreach (var child in panel.Children)
        {
            if (child is TextBox tb && tb.Tag is string t && t == tag)
            {
                tb.Text = value;
                return;
            }
            if (child is Panel p)
            {
                SetFieldValue(p, tag, value);
            }
            else if (child is Grid g)
            {
                foreach (var gc in g.Children)
                {
                    if (gc is TextBox gtb && gtb.Tag is string gt && gt == tag)
                    {
                        gtb.Text = value;
                        return;
                    }
                }
            }
        }
    }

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

    private void ShowTestResultsInWebView(string title, Dictionary<string, string> data, bool? overallResult = null)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { background: #1e1e1e; color: #d4d4d4; font-family: 'Segoe UI', sans-serif; padding: 20px; margin: 0; }");
        sb.AppendLine("h1 { color: #569cd6; font-size: 20px; margin-bottom: 16px; }");
        sb.AppendLine(".badge { display: inline-block; padding: 4px 12px; border-radius: 4px; font-weight: bold; font-size: 14px; margin-bottom: 16px; }");
        sb.AppendLine(".pass { background: #2d5a2d; color: #4ec94e; }");
        sb.AppendLine(".fail { background: #5a2d2d; color: #e04e4e; }");
        sb.AppendLine("table { width: 100%; border-collapse: collapse; margin-top: 12px; }");
        sb.AppendLine("th { text-align: left; background: #2d2d30; color: #9cdcfe; padding: 8px 12px; border: 1px solid #3e3e42; font-size: 13px; }");
        sb.AppendLine("td { padding: 6px 12px; border: 1px solid #3e3e42; font-size: 13px; word-break: break-all; }");
        sb.AppendLine("tr:nth-child(even) { background: #252526; }");
        sb.AppendLine("tr:hover { background: #2a2d2e; }");
        sb.AppendLine(".key { color: #9cdcfe; font-family: 'Cascadia Code', 'Consolas', monospace; }");
        sb.AppendLine(".val { color: #ce9178; font-family: 'Cascadia Code', 'Consolas', monospace; }");
        sb.AppendLine(".cond-pass { color: #4ec94e; } .cond-fail { color: #e04e4e; }");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine($"<h1>{System.Net.WebUtility.HtmlEncode(title)}</h1>");

        if (overallResult.HasValue)
        {
            var cssClass = overallResult.Value ? "pass" : "fail";
            var label = overallResult.Value ? "✅ Conditions MET" : "❌ Conditions NOT MET";
            sb.AppendLine($"<div class='badge {cssClass}'>{label}</div>");
        }

        // Conditions section
        var conditions = data.Where(k => k.Key.StartsWith("condition_")).OrderBy(k => k.Key).ToList();
        if (conditions.Count > 0)
        {
            sb.AppendLine("<h2 style='color:#dcdcaa;font-size:16px;margin-top:20px;'>Condition Details</h2>");
            sb.AppendLine("<table><tr><th>#</th><th>Result</th><th>Detail</th></tr>");
            int i = 1;
            foreach (var c in conditions)
            {
                var isPass = c.Value.Contains("[PASS]");
                var cls = isPass ? "cond-pass" : "cond-fail";
                sb.AppendLine($"<tr><td>{i++}</td><td class='{cls}'>{(isPass ? "PASS" : "FAIL")}</td><td>{System.Net.WebUtility.HtmlEncode(c.Value)}</td></tr>");
            }
            sb.AppendLine("</table>");
        }

        // Data section
        var dataEntries = data.Where(k => !k.Key.StartsWith("condition_") && k.Key != "__overall__" && !k.Key.StartsWith("_")).OrderBy(k => k.Key).ToList();
        if (dataEntries.Count > 0)
        {
            sb.AppendLine($"<h2 style='color:#dcdcaa;font-size:16px;margin-top:20px;'>Fetched Data ({dataEntries.Count} entries)</h2>");
            sb.AppendLine("<table><tr><th>Key</th><th>Value</th></tr>");
            foreach (var kvp in dataEntries)
            {
                var displayVal = kvp.Value.Length > 500 ? kvp.Value[..500] + "..." : kvp.Value;
                sb.AppendLine($"<tr><td class='key'>{System.Net.WebUtility.HtmlEncode(kvp.Key)}</td><td class='val'>{System.Net.WebUtility.HtmlEncode(displayVal)}</td></tr>");
            }
            sb.AppendLine("</table>");
        }
        else if (conditions.Count == 0)
        {
            sb.AppendLine("<p style='color:#808080;'>No data returned.</p>");
        }

        sb.AppendLine("</body></html>");

        var window = new Window
        {
            Title = title,
            Width = 800,
            Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = new SolidColorBrush(Color.FromRgb(0x1e, 0x1e, 0x1e))
        };

        var webView = new Microsoft.Web.WebView2.Wpf.WebView2();
        window.Content = webView;
        window.Loaded += async (s, e) =>
        {
            await webView.EnsureCoreWebView2Async(null);
            webView.NavigateToString(sb.ToString());
        };
        window.Closed += (s, e) => webView.Dispose();
        window.ShowDialog();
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
