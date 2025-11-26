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

        private FlowDocument ConvertHtmlToFlowDocument(string html)
        {
            var document = new FlowDocument
            {
                FontSize = 14,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                Foreground = System.Windows.Media.Brushes.White,
                Background = System.Windows.Media.Brushes.Transparent
            };

            // Simple HTML to FlowDocument conversion
            // This is a basic implementation - for better results, consider using a dedicated HTML to FlowDocument library
            var lines = html.Split(new[] { "<p>", "</p>", "<br>", "<br/>" }, StringSplitOptions.RemoveEmptyEntries);
            
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                
                var cleanLine = System.Text.RegularExpressions.Regex.Replace(line, "<.*?>", string.Empty);
                cleanLine = System.Net.WebUtility.HtmlDecode(cleanLine);
                
                if (!string.IsNullOrWhiteSpace(cleanLine))
                {
                    var paragraph = new Paragraph();
                    
                    // Handle bold, italic, and code formatting
                    var segments = SplitByFormatting(cleanLine);
                    foreach (var segment in segments)
                    {
                        paragraph.Inlines.Add(segment);
                    }
                    
                    document.Blocks.Add(paragraph);
                }
            }

            if (document.Blocks.Count == 0)
            {
                document.Blocks.Add(new Paragraph(new Run(System.Net.WebUtility.HtmlDecode(html))));
            }

            return document;
        }

        private List<Inline> SplitByFormatting(string text)
        {
            var inlines = new List<Inline>();
            
            // Simple pattern matching for markdown-style formatting
            var boldPattern = @"\*\*(.*?)\*\*";
            var italicPattern = @"\*(.*?)\*";
            var codePattern = @"`(.*?)`";
            
            var parts = System.Text.RegularExpressions.Regex.Split(text, 
                $"({boldPattern}|{italicPattern}|{codePattern})");
            
            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part)) continue;
                
                if (System.Text.RegularExpressions.Regex.IsMatch(part, boldPattern))
                {
                    var content = System.Text.RegularExpressions.Regex.Match(part, boldPattern).Groups[1].Value;
                    inlines.Add(new Run(content) { FontWeight = FontWeights.Bold });
                }
                else if (System.Text.RegularExpressions.Regex.IsMatch(part, italicPattern))
                {
                    var content = System.Text.RegularExpressions.Regex.Match(part, italicPattern).Groups[1].Value;
                    inlines.Add(new Run(content) { FontStyle = FontStyles.Italic });
                }
                else if (System.Text.RegularExpressions.Regex.IsMatch(part, codePattern))
                {
                    var content = System.Text.RegularExpressions.Regex.Match(part, codePattern).Groups[1].Value;
                    inlines.Add(new Run(content) 
                    { 
                        FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                        Background = System.Windows.Media.Brushes.DarkGray,
                        Foreground = System.Windows.Media.Brushes.White
                    });
                }
                else
                {
                    inlines.Add(new Run(part));
                }
            }
            
            return inlines;
        }
    }
}
