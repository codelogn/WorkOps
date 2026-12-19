using System.Windows;
using System.Windows.Documents;
using Markdig;

namespace WinWork.UI.Utils;

/// <summary>
/// Markdown -&gt; FlowDocument rendering, shared by <see cref="WinWork.UI.Controls.MarkdownTextBox"/>'s
/// preview pane and <see cref="WinWork.UI.Views.NotesWindow"/> (so opening a plain/Markdown note in
/// the rich-text editor renders it formatted instead of as one flat paragraph). Extracted from
/// MarkdownTextBox's original implementation rather than reimplemented, to avoid a second copy
/// drifting out of sync with the first.
/// </summary>
public static class MarkdownFlowDocumentConverter
{
    private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    public static FlowDocument Convert(string? markdownText)
    {
        var document = new FlowDocument
        {
            FontSize = 14,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            Foreground = System.Windows.Media.Brushes.White,
            Background = System.Windows.Media.Brushes.Transparent,
            PagePadding = new Thickness(0)
        };

        if (string.IsNullOrWhiteSpace(markdownText))
            return document;

        var markdownDocument = Markdown.Parse(markdownText, _pipeline);

        foreach (var block in markdownDocument)
        {
            if (block is Markdig.Syntax.ParagraphBlock paragraphBlock)
            {
                var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
                AddInlines(paragraph, paragraphBlock.Inline);
                document.Blocks.Add(paragraph);
            }
            else if (block is Markdig.Syntax.HeadingBlock headingBlock)
            {
                var paragraph = new Paragraph { Margin = new Thickness(0, 10, 0, 10) };
                AddInlines(paragraph, headingBlock.Inline);

                paragraph.FontSize = headingBlock.Level switch
                {
                    1 => 24,
                    2 => 20,
                    3 => 18,
                    4 => 16,
                    _ => 14
                };
                paragraph.FontWeight = FontWeights.Bold;
                document.Blocks.Add(paragraph);
            }
            else if (block is Markdig.Syntax.ListBlock listBlock)
            {
                var list = new List { Margin = new Thickness(0, 0, 0, 10) };

                foreach (var item in listBlock)
                {
                    if (item is Markdig.Syntax.ListItemBlock listItem)
                    {
                        var listItemPara = new Paragraph();
                        foreach (var subBlock in listItem)
                        {
                            if (subBlock is Markdig.Syntax.ParagraphBlock subPara)
                            {
                                AddInlines(listItemPara, subPara.Inline);
                            }
                        }
                        list.ListItems.Add(new ListItem(listItemPara));
                    }
                }
                document.Blocks.Add(list);
            }
            else if (block is Markdig.Syntax.CodeBlock codeBlock)
            {
                var paragraph = new Paragraph
                {
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(40, 40, 40)),
                    Padding = new Thickness(10),
                    Margin = new Thickness(0, 0, 0, 10),
                    FontFamily = new System.Windows.Media.FontFamily("Consolas")
                };

                var code = codeBlock is Markdig.Syntax.FencedCodeBlock fenced
                    ? string.Join("\n", fenced.Lines)
                    : codeBlock.ToString();

                paragraph.Inlines.Add(new Run(code));
                document.Blocks.Add(paragraph);
            }
            else
            {
                var paragraph = new Paragraph();
                paragraph.Inlines.Add(new Run(block.ToString()));
                document.Blocks.Add(paragraph);
            }
        }

        if (document.Blocks.Count == 0)
        {
            document.Blocks.Add(new Paragraph(new Run(markdownText)));
        }

        return document;
    }

    private static void AddInlines(Paragraph paragraph, Markdig.Syntax.Inlines.ContainerInline? inline)
    {
        if (inline == null) return;

        foreach (var child in inline)
        {
            if (child is Markdig.Syntax.Inlines.LiteralInline literal)
            {
                paragraph.Inlines.Add(new Run(literal.Content.ToString()));
            }
            else if (child is Markdig.Syntax.Inlines.EmphasisInline emphasis)
            {
                var run = new Run();

                if (emphasis.FirstChild is Markdig.Syntax.Inlines.LiteralInline emphLiteral)
                {
                    run.Text = emphLiteral.Content.ToString();
                }

                if (emphasis.DelimiterCount == 2) // Bold
                {
                    run.FontWeight = FontWeights.Bold;
                }
                else if (emphasis.DelimiterCount == 1) // Italic
                {
                    run.FontStyle = FontStyles.Italic;
                }

                paragraph.Inlines.Add(run);
            }
            else if (child is Markdig.Syntax.Inlines.CodeInline code)
            {
                var run = new Run(code.Content)
                {
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(60, 60, 60)),
                    Foreground = System.Windows.Media.Brushes.LightGreen
                };
                paragraph.Inlines.Add(run);
            }
            else if (child is Markdig.Syntax.Inlines.LinkInline link)
            {
                var hyperlink = new Hyperlink
                {
                    NavigateUri = new Uri(link.Url ?? "", UriKind.RelativeOrAbsolute),
                    Foreground = System.Windows.Media.Brushes.LightBlue
                };

                if (link.FirstChild is Markdig.Syntax.Inlines.LiteralInline linkText)
                {
                    hyperlink.Inlines.Add(new Run(linkText.Content.ToString()));
                }

                paragraph.Inlines.Add(hyperlink);
            }
            else if (child is Markdig.Syntax.Inlines.LineBreakInline)
            {
                paragraph.Inlines.Add(new LineBreak());
            }
            else if (child is Markdig.Syntax.Inlines.ContainerInline container)
            {
                AddInlines(paragraph, container);
            }
        }
    }
}
