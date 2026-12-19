using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace WinWork.UI.Controls
{
    public partial class MarkdownTextBox : UserControl
    {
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
            if (FormattingToolbar != null)
                FormattingToolbar.Visibility = Visibility.Visible;
        }

        private void PreviewModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (EditModeButton == null || EditTextBox == null || PreviewScrollViewer == null)
                return;

            EditModeButton.IsChecked = false;
            EditTextBox.Visibility = Visibility.Collapsed;
            PreviewScrollViewer.Visibility = Visibility.Visible;
            if (FormattingToolbar != null)
                FormattingToolbar.Visibility = Visibility.Collapsed;
            UpdatePreview();
        }

        // ─── Formatting toolbar ──────────────────────────────────────────────
        // Each handler edits EditTextBox.Text/Selection directly; the existing TextChanged
        // handler picks up the change and updates the bound Text property + preview, same as if
        // the user had typed the syntax by hand.

        private void BoldButton_Click(object sender, RoutedEventArgs e) => WrapSelection("**", "**");
        private void ItalicButton_Click(object sender, RoutedEventArgs e) => WrapSelection("*", "*");
        private void CodeButton_Click(object sender, RoutedEventArgs e) => WrapSelection("`", "`");
        private void HeadingButton_Click(object sender, RoutedEventArgs e) => InsertAtLineStart("## ");
        private void BulletListButton_Click(object sender, RoutedEventArgs e) => InsertAtLineStart("- ");
        private void NumberedListButton_Click(object sender, RoutedEventArgs e) => InsertAtLineStart("1. ");

        private void LinkButton_Click(object sender, RoutedEventArgs e)
        {
            if (EditTextBox == null) return;

            int start = EditTextBox.SelectionStart;
            int length = EditTextBox.SelectionLength;
            string linkText = length > 0 ? EditTextBox.Text.Substring(start, length) : "text";
            string replacement = $"[{linkText}](url)";

            EditTextBox.Text = EditTextBox.Text.Remove(start, length).Insert(start, replacement);

            // Select "url" so the user can immediately type/paste the real address.
            int urlStart = start + linkText.Length + 3; // "[" + linkText + "]("
            EditTextBox.SelectionStart = urlStart;
            EditTextBox.SelectionLength = 3;
            EditTextBox.Focus();
        }

        /// <summary>Wraps the current selection in markdown syntax, or inserts an empty pair with the caret between them if nothing is selected.</summary>
        private void WrapSelection(string prefix, string suffix)
        {
            if (EditTextBox == null) return;

            int start = EditTextBox.SelectionStart;
            int length = EditTextBox.SelectionLength;
            string selected = EditTextBox.Text.Substring(start, length);
            string replacement = prefix + selected + suffix;

            EditTextBox.Text = EditTextBox.Text.Remove(start, length).Insert(start, replacement);

            if (length == 0)
            {
                EditTextBox.SelectionStart = start + prefix.Length;
                EditTextBox.SelectionLength = 0;
            }
            else
            {
                EditTextBox.SelectionStart = start;
                EditTextBox.SelectionLength = replacement.Length;
            }
            EditTextBox.Focus();
        }

        /// <summary>Inserts a prefix at the start of the line the caret is currently on (for heading/list syntax).</summary>
        private void InsertAtLineStart(string prefix)
        {
            if (EditTextBox == null) return;

            int caret = EditTextBox.SelectionStart;
            string text = EditTextBox.Text;
            int lineStart = text.LastIndexOf('\n', Math.Max(0, caret - 1)) + 1;

            EditTextBox.Text = text.Insert(lineStart, prefix);
            EditTextBox.SelectionStart = caret + prefix.Length;
            EditTextBox.SelectionLength = 0;
            EditTextBox.Focus();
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

                    var flowDocument = WinWork.UI.Utils.MarkdownFlowDocumentConverter.Convert(markdownText);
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

    }
}
