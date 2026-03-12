using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml;

namespace WinWork.UI.Views;

public partial class XmlPathPickerWindow : Window
{
    public string? SelectedXPath { get; private set; }

    private readonly string _url;
    private readonly Dictionary<string, string>? _headers;

    public XmlPathPickerWindow(string url, Dictionary<string, string>? headers = null)
    {
        InitializeComponent();
        _url = url;
        _headers = headers;
        Loaded += async (_, _) => await LoadXmlAsync();
    }

    private async Task LoadXmlAsync()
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

            var xmlDoc = new XmlDocument() { XmlResolver = null };
            xmlDoc.LoadXml(content);

            if (xmlDoc.DocumentElement != null)
            {
                BuildTreeFromXml(xmlDoc.DocumentElement, XmlTree.Items);
            }
        }
        catch (Exception ex)
        {
            XmlTree.Items.Add(new TreeViewItem
            {
                Header = $"Error loading XML: {ex.Message}",
                Foreground = System.Windows.Media.Brushes.OrangeRed
            });
        }
    }

    private void BuildTreeFromXml(XmlNode node, ItemCollection parent)
    {
        if (node is XmlElement element)
        {
            var xpath = GetXPath(element);
            var headerText = $"<{element.LocalName}>";

            // Show attributes inline
            if (element.Attributes.Count > 0)
            {
                var attrs = new List<string>();
                foreach (XmlAttribute attr in element.Attributes)
                    attrs.Add($"{attr.Name}=\"{attr.Value}\"");
                headerText = $"<{element.LocalName} {string.Join(" ", attrs)}>";
            }

            // If element has only text content (leaf), show it inline
            if (element.ChildNodes.Count == 1 && element.ChildNodes[0] is XmlText textNode)
            {
                var text = textNode.Value?.Trim() ?? "";
                if (text.Length > 80) text = text[..77] + "...";
                headerText += $" {text}";
            }

            var item = new TreeViewItem
            {
                Header = headerText,
                Tag = xpath,
                IsExpanded = parent == XmlTree.Items // expand root
            };
            parent.Add(item);

            // Recurse into child elements
            foreach (XmlNode child in element.ChildNodes)
            {
                if (child is XmlElement)
                    BuildTreeFromXml(child, item.Items);
            }
        }
    }

    private static string GetXPath(XmlNode node)
    {
        var parts = new List<string>();
        var current = node;
        while (current != null && current.NodeType == XmlNodeType.Element)
        {
            var name = current.LocalName;
            // Count same-named siblings to add position predicate
            var parent = current.ParentNode;
            if (parent != null)
            {
                int count = 0, position = 0;
                foreach (XmlNode sibling in parent.ChildNodes)
                {
                    if (sibling.NodeType == XmlNodeType.Element && sibling.LocalName == name)
                    {
                        count++;
                        if (sibling == current) position = count;
                    }
                }
                if (count > 1)
                    name += $"[{position}]";
            }
            parts.Insert(0, name);
            current = current.ParentNode;
        }
        return "/" + string.Join("/", parts);
    }

    private void XmlTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is string path)
        {
            PathInfoText.Text = path;
            SelectButton.IsEnabled = true;
        }
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        SelectedXPath = PathInfoText.Text;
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
