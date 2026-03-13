using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WinWork.UI.Views;

public partial class JsonPathPickerWindow : Window
{
    public string? SelectedJsonPath { get; private set; }

    private readonly string _url;
    private readonly Dictionary<string, string>? _headers;

    public JsonPathPickerWindow(string url, Dictionary<string, string>? headers = null)
    {
        InitializeComponent();
        _url = url;
        _headers = headers;
        Loaded += async (_, _) => await LoadJsonAsync();
    }

    private async Task LoadJsonAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            if (_headers != null)
            {
                foreach (var h in _headers)
                    client.DefaultRequestHeaders.TryAddWithoutValidation(h.Key, h.Value);
            }

            var response = await client.GetAsync(_url);
            var content = await response.Content.ReadAsStringAsync();

            var node = JsonNode.Parse(content);
            if (node != null)
            {
                BuildTreeFromJson(node, "$", JsonTree.Items);
            }
        }
        catch (Exception ex)
        {
            JsonTree.Items.Add(new TreeViewItem
            {
                Header = $"Error loading JSON: {ex.Message}",
                Foreground = System.Windows.Media.Brushes.OrangeRed
            });
        }
    }

    private void BuildTreeFromJson(JsonNode node, string currentPath, ItemCollection parent)
    {
        if (node is JsonObject obj)
        {
            foreach (var prop in obj)
            {
                var childPath = currentPath == "$" ? prop.Key : $"{currentPath}.{prop.Key}";
                var item = new TreeViewItem { Tag = childPath };

                if (prop.Value is JsonObject || prop.Value is JsonArray)
                {
                    item.Header = FormatHeader(prop.Key, prop.Value);
                    parent.Add(item);
                    if (prop.Value != null)
                        BuildTreeFromJson(prop.Value, childPath, item.Items);
                }
                else
                {
                    var valueStr = prop.Value?.ToJsonString()?.Trim('"') ?? "null";
                    if (valueStr.Length > 80) valueStr = valueStr[..77] + "...";
                    item.Header = $"{prop.Key}: {valueStr}";
                    parent.Add(item);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            for (int i = 0; i < arr.Count; i++)
            {
                var childPath = $"{currentPath}[{i}]";
                var item = new TreeViewItem { Tag = childPath };

                if (arr[i] is JsonObject || arr[i] is JsonArray)
                {
                    item.Header = FormatHeader($"[{i}]", arr[i]);
                    parent.Add(item);
                    if (arr[i] != null)
                        BuildTreeFromJson(arr[i]!, childPath, item.Items);
                }
                else
                {
                    var valueStr = arr[i]?.ToJsonString()?.Trim('"') ?? "null";
                    if (valueStr.Length > 80) valueStr = valueStr[..77] + "...";
                    item.Header = $"[{i}]: {valueStr}";
                    item.Tag = childPath;
                    parent.Add(item);
                }
            }
        }
    }

    private static string FormatHeader(string key, JsonNode? node)
    {
        if (node is JsonObject obj)
            return $"{key} {{{obj.Count}}}";
        if (node is JsonArray arr)
            return $"{key} [{arr.Count}]";
        return key;
    }

    private void JsonTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is string path)
        {
            // Strip leading "$." for display
            var displayPath = path.StartsWith("$.") ? path[2..] : path == "$" ? "" : path;
            PathInfoText.Text = displayPath;
            SelectButton.IsEnabled = !string.IsNullOrEmpty(displayPath);
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        SelectedJsonPath = PathInfoText.Text;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }
}
