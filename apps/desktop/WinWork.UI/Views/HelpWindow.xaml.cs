using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using WinWork.UI.Help;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class HelpWindow : Window
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    private readonly HelpTopicService _topics = HelpTopicService.Instance;
    private bool _suppressSelection;

    public HelpWindow()
    {
        InitializeComponent();
        WindowTracking.Track(this, "HelpWindow");
        Loaded += (_, _) =>
        {
            RefreshTopicList();
            if (TopicList.SelectedItem == null && _topics.Topics.Count > 0)
                NavigateToTopic("getting-started");
        };
    }

    public void NavigateToTopic(string? topicId)
    {
        var topic = _topics.GetById(topicId) ?? _topics.GetById("getting-started") ?? _topics.Topics.FirstOrDefault();
        if (topic == null)
        {
            ShowPlainText("No help topics found. Ensure Help/topics is present next to the application.");
            return;
        }

        _suppressSelection = true;
        try
        {
            RefreshTopicList(SearchBox.Text);
            TopicList.SelectedItem = _topics.Search(SearchBox.Text).FirstOrDefault(t => t.Id == topic.Id) ?? topic;
        }
        finally
        {
            _suppressSelection = false;
        }

        RenderTopic(topic);
    }

    private void RefreshTopicList(string? query = null)
    {
        var items = _topics.Search(query).ToList();
        TopicList.ItemsSource = items;
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var selectedId = (TopicList.SelectedItem as HelpTopicInfo)?.Id;
        RefreshTopicList(SearchBox.Text);
        if (!string.IsNullOrEmpty(selectedId))
        {
            _suppressSelection = true;
            try
            {
                TopicList.SelectedItem = (TopicList.ItemsSource as IEnumerable<HelpTopicInfo>)
                    ?.FirstOrDefault(t => t.Id == selectedId);
            }
            finally
            {
                _suppressSelection = false;
            }
        }
    }

    private void TopicList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (TopicList.SelectedItem is HelpTopicInfo topic)
            RenderTopic(topic);
    }

    private void RenderTopic(HelpTopicInfo topic)
    {
        try
        {
            var doc = ConvertMarkdown(topic.Body);
            DocumentViewer.Document = doc;
            ContentScroll.ScrollToHome();
        }
        catch (Exception ex)
        {
            ShowPlainText($"Failed to render topic '{topic.Id}': {ex.Message}");
        }
    }

    private void ShowPlainText(string text)
    {
        var doc = new FlowDocument
        {
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            PagePadding = new Thickness(0)
        };
        doc.Blocks.Add(new Paragraph(new Run(text)));
        DocumentViewer.Document = doc;
    }

    private FlowDocument ConvertMarkdown(string markdown)
    {
        var doc = new FlowDocument
        {
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            PagePadding = new Thickness(0)
        };

        var md = Markdig.Markdown.Parse(markdown ?? "", Pipeline);
        foreach (var block in md)
        {
            if (block is HeadingBlock heading)
            {
                var p = new Paragraph
                {
                    FontWeight = FontWeights.SemiBold,
                    FontSize = heading.Level switch { 1 => 22, 2 => 18, 3 => 16, _ => 14 },
                    Margin = new Thickness(0, heading.Level == 1 ? 0 : 14, 0, 8)
                };
                AddInlines(p, heading.Inline);
                doc.Blocks.Add(p);
            }
            else if (block is ParagraphBlock para)
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
                AddInlines(p, para.Inline);
                doc.Blocks.Add(p);
            }
            else if (block is ListBlock list)
            {
                var listItem = new System.Windows.Documents.List
                {
                    MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                foreach (var item in list)
                {
                    if (item is not ListItemBlock listItemBlock) continue;
                    var li = new ListItem();
                    foreach (var sub in listItemBlock)
                    {
                        if (sub is ParagraphBlock subPara)
                        {
                            var p = new Paragraph();
                            AddInlines(p, subPara.Inline);
                            li.Blocks.Add(p);
                        }
                    }
                    listItem.ListItems.Add(li);
                }
                doc.Blocks.Add(listItem);
            }
            else if (block is CodeBlock code)
            {
                var text = code is FencedCodeBlock fenced
                    ? string.Concat(fenced.Lines.Lines.Select(l => l.ToString())).TrimEnd()
                    : code.Lines.ToString();
                var p = new Paragraph(new Run(text ?? ""))
                {
                    FontFamily = new FontFamily("Consolas"),
                    Background = new SolidColorBrush(Color.FromRgb(40, 40, 44)),
                    Foreground = Brushes.LightGreen,
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                doc.Blocks.Add(p);
            }
            else if (block is Markdig.Extensions.Tables.Table table)
            {
                var grid = new System.Windows.Documents.Table
                {
                    CellSpacing = 0,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(80, 80, 80)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                grid.RowGroups.Add(new TableRowGroup());
                foreach (var row in table)
                {
                    if (row is not Markdig.Extensions.Tables.TableRow mdRow) continue;
                    var tr = new System.Windows.Documents.TableRow();
                    foreach (var cell in mdRow)
                    {
                        if (cell is not Markdig.Extensions.Tables.TableCell mdCell) continue;
                        var tc = new System.Windows.Documents.TableCell
                        {
                            BorderBrush = new SolidColorBrush(Color.FromRgb(80, 80, 80)),
                            BorderThickness = new Thickness(0.5),
                            Padding = new Thickness(6, 4, 6, 4)
                        };
                        foreach (var cellBlock in mdCell)
                        {
                            if (cellBlock is ParagraphBlock cellPara)
                            {
                                var p = new Paragraph();
                                AddInlines(p, cellPara.Inline);
                                tc.Blocks.Add(p);
                            }
                        }
                        tr.Cells.Add(tc);
                    }
                    grid.RowGroups[0].Rows.Add(tr);
                }
                doc.Blocks.Add(grid);
            }
        }

        return doc;
    }

    private void AddInlines(Paragraph paragraph, ContainerInline? inline)
    {
        if (inline == null) return;
        foreach (var child in inline)
        {
            if (child is LiteralInline literal)
            {
                paragraph.Inlines.Add(new Run(literal.Content.ToString()));
            }
            else if (child is EmphasisInline emphasis)
            {
                var run = new Run();
                // Every literal, not only the first: a label such as "Test & pair" can be parsed as several.
                run.Text = string.Concat(emphasis.Descendants<LiteralInline>().Select(l => l.Content.ToString()));
                run.FontWeight = emphasis.DelimiterCount >= 2 ? FontWeights.Bold : FontWeights.Normal;
                run.FontStyle = emphasis.DelimiterCount == 1 ? FontStyles.Italic : FontStyles.Normal;
                if (emphasis.DelimiterCount >= 2)
                    run.FontWeight = FontWeights.Bold;
                paragraph.Inlines.Add(run);
            }
            else if (child is CodeInline code)
            {
                paragraph.Inlines.Add(new Run(code.Content)
                {
                    FontFamily = new FontFamily("Consolas"),
                    Background = new SolidColorBrush(Color.FromRgb(50, 50, 55)),
                    Foreground = Brushes.LightGreen
                });
            }
            else if (child is LinkInline link)
            {
                var url = link.Url ?? "";
                var text = link.FirstChild is LiteralInline linkText
                    ? linkText.Content.ToString()
                    : url;

                if (url.StartsWith("winwork:", StringComparison.OrdinalIgnoreCase))
                {
                    var hyperlink = new Hyperlink(new Run(text))
                    {
                        Foreground = new SolidColorBrush(Color.FromRgb(120, 190, 255)),
                        Cursor = Cursors.Hand
                    };
                    hyperlink.Click += (_, _) => HandleWinWorkLink(url);
                    paragraph.Inlines.Add(hyperlink);
                }
                else if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                {
                    var hyperlink = new Hyperlink(new Run(text))
                    {
                        NavigateUri = uri,
                        Foreground = new SolidColorBrush(Color.FromRgb(120, 190, 255))
                    };
                    hyperlink.RequestNavigate += (_, e) =>
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true });
                            e.Handled = true;
                        }
                        catch { }
                    };
                    paragraph.Inlines.Add(hyperlink);
                }
                else
                {
                    paragraph.Inlines.Add(new Run(text));
                }
            }
            else if (child is LineBreakInline)
            {
                paragraph.Inlines.Add(new LineBreak());
            }
            else if (child is ContainerInline container)
            {
                AddInlines(paragraph, container);
            }
        }
    }

    private void HandleWinWorkLink(string url)
    {
        // winwork:action/open-spreadsheet  or  winwork:topic/search
        var withoutScheme = url.Length > 8 ? url.Substring(8) : "";
        if (withoutScheme.StartsWith("action/", StringComparison.OrdinalIgnoreCase))
        {
            HelpLauncher.ExecuteAction(withoutScheme.Substring("action/".Length));
        }
        else if (withoutScheme.StartsWith("topic/", StringComparison.OrdinalIgnoreCase))
        {
            NavigateToTopic(withoutScheme.Substring("topic/".Length));
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
