using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Markdig;

namespace WinWork.UI.Controls
{
    public partial class MarkdownTextBox : UserControl
    {
        private static readonly MarkdownPipeline _markdownPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();

        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(
                nameof(Text),
                typeof(string),
                typeof(MarkdownTextBox),
                new FrameworkPropertyMetadata(
                    string.Empty,
                    FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    OnTextPropertyChanged));

        public static readonly DependencyProperty ControlHeightProperty =
            DependencyProperty.Register(
                nameof(ControlHeight),
                typeof(double),
                typeof(MarkdownTextBox),
                new PropertyMetadata(100.0, OnControlHeightPropertyChanged));

        public MarkdownTextBox()
        {
            InitializeComponent();
            EditTextBox.Text = string.Empty;
            EditModeButton.IsChecked = true; // Set after InitializeComponent to avoid null reference
        }

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public double ControlHeight
        {
            get => (double)GetValue(ControlHeightProperty);
            set => SetValue(ControlHeightProperty, value);
        }

        public string SelectedText
        {
            get => EditTextBox?.SelectedText ?? string.Empty;
        }

        private static void OnTextPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MarkdownTextBox control && control.EditTextBox != null)
            {
                var newText = e.NewValue as string ?? string.Empty;
                if (control.EditTextBox.Text != newText)
                {
                    control.EditTextBox.Text = newText;
                }
                control.UpdatePreview();
            }
        }

        private static void OnControlHeightPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MarkdownTextBox control && e.NewValue is double height && control.EditTextBox != null && control.PreviewScrollViewer != null)
            {
                control.EditTextBox.Height = height;
                control.PreviewScrollViewer.Height = height;
            }
        }

        private void EditTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (EditTextBox == null)
                return;

            Text = EditTextBox.Text;
            UpdatePreview();
        }

        private void EditModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (PreviewModeButton == null || EditTextBox == null || PreviewScrollViewer == null)
                return;

            PreviewModeButton.IsChecked = false;
            EditTextBox.Visibility = Visibility.Visible;
            PreviewScrollViewer.Visibility = Visibility.Collapsed;
        }

        private void PreviewModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (EditModeButton == null || EditTextBox == null || PreviewScrollViewer == null)
                return;

            EditModeButton.IsChecked = false;
            EditTextBox.Visibility = Visibility.Collapsed;
            PreviewScrollViewer.Visibility = Visibility.Visible;
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            // Add null checks for controls
            if (PreviewModeButton == null || PreviewDocumentViewer == null || EditTextBox == null)
                return;

            // Only update if preview mode is active
            if (PreviewModeButton.IsChecked == true)
            {
                try
                {
                    var markdownText = EditTextBox.Text;
                    if (string.IsNullOrWhiteSpace(markdownText))
                    {
                        var emptyDoc = new FlowDocument();
                        emptyDoc.Blocks.Add(new Paragraph(new Run("No content to preview...") 
                        { 
                            Foreground = System.Windows.Media.Brushes.Gray 
                        }));
                        PreviewDocumentViewer.Document = emptyDoc;
                        return;
                    }

                    var flowDocument = ConvertMarkdownToFlowDocument(markdownText);
                    PreviewDocumentViewer.Document = flowDocument;
                }
                catch (Exception ex)
                {
                    var errorDoc = new FlowDocument();
                    errorDoc.Blocks.Add(new Paragraph(new Run($"Error rendering preview: {ex.Message}") 
                    { 
                        Foreground = System.Windows.Media.Brushes.Red 
                    }));
                    PreviewDocumentViewer.Document = errorDoc;
                }
            }
        }

        private FlowDocument ConvertMarkdownToFlowDocument(string markdownText)
        {
            var document = new FlowDocument
            {
                FontSize = 14,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                Foreground = System.Windows.Media.Brushes.White,
                Background = System.Windows.Media.Brushes.Transparent,
                PagePadding = new Thickness(0)
            };

            // Parse markdown using Markdig
            var markdownDocument = Markdown.Parse(markdownText, _markdownPipeline);
            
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
                    
                    // Set font size based on heading level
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
                    // Fallback for other block types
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

        private void AddInlines(Paragraph paragraph, Markdig.Syntax.Inlines.ContainerInline? inline)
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
                    
                    // Add the emphasized content
                    if (emphasis.FirstChild is Markdig.Syntax.Inlines.LiteralInline emphLiteral)
                    {
                        run.Text = emphLiteral.Content.ToString();
                    }
                    
                    // Apply formatting based on delimiter count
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
                    // Recursively process nested inlines
                    AddInlines(paragraph, container);
                }
            }
        }
    }
}
