using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WinWork.Models;

namespace WinWork.UI.Views;

public partial class LinkPickerDialog : Window
{
    public Link? SelectedLink { get; private set; }

    private readonly IReadOnlyList<Link> _allLinks;

    private record LinkItem(int Id, string Name, string Icon, Link Link);

    public LinkPickerDialog(IReadOnlyList<Link> links)
    {
        InitializeComponent();
        _allLinks = links;
        PopulateList(string.Empty);
    }

    private void PopulateList(string filter)
    {
        var items = _allLinks
            .Where(l => string.IsNullOrWhiteSpace(filter) || l.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(l => new LinkItem(l.Id, l.Name, GetIcon(l.Type), l))
            .ToList();
        LinksList.ItemsSource = items;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PopulateList(SearchBox.Text);
    }

    private void LinksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        InsertButton.IsEnabled = LinksList.SelectedItem is LinkItem;
    }

    private void LinksList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (LinksList.SelectedItem is LinkItem item)
        {
            SelectedLink = item.Link;
            DialogResult = true;
        }
    }

    private void InsertButton_Click(object sender, RoutedEventArgs e)
    {
        if (LinksList.SelectedItem is LinkItem item)
        {
            SelectedLink = item.Link;
            DialogResult = true;
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private static string GetIcon(LinkType type) => type switch
    {
        LinkType.WebUrl => "🌐",
        LinkType.FilePath => "📄",
        LinkType.FolderPath => "📂",
        LinkType.Application => "💻",
        LinkType.Notes => "📝",
        LinkType.Terminal => "🖥️",
        LinkType.ToDo => "☑️",
        LinkType.WebView => "🌐",
        LinkType.Slideshow => "🖼️",
        LinkType.StickyNote => "📌",
        LinkType.Terminals => "🖥️",
        LinkType.Server => "🗄️",
        LinkType.Whiteboard => "🎨",
        LinkType.Spreadsheet => "📊",
        _ => "🔗"
    };
}
