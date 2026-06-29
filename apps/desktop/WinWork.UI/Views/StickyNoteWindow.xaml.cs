using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;
using WinWork.Models;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.UI.Views;

public partial class StickyNoteWindow : Window
{
    private readonly StickyNoteViewModel _viewModel;
    private readonly DispatcherTimer _autoSaveTimer;
    private IDataChangeNotifier? _changeNotifier;

    public StickyNoteWindow(ILinkService linkService, Link link)
    {
        InitializeComponent();

        _viewModel = new StickyNoteViewModel(linkService, link);
        DataContext = _viewModel;

        SubscribeToDataChanges();
        Topmost = _viewModel.IsPinned;
        UpdatePinButtonVisual();

        // Subscribe to close request
        _viewModel.CloseRequested += OnCloseRequested;

        // Auto-save timer (debounced - saves 1.5s after last change)
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _autoSaveTimer.Tick += (s, e) =>
        {
            _autoSaveTimer.Stop();
            _viewModel.AutoSave();
        };

        // Apply the saved background color to the border
        _viewModel.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(StickyNoteViewModel.BackgroundColor))
            {
                ApplyBackgroundColor(_viewModel.BackgroundColor);
            }
            if (e.PropertyName == nameof(StickyNoteViewModel.FontColor))
            {
                ApplyFontColor(_viewModel.FontColor);
            }
            // Restart auto-save timer on any property change
            RestartAutoSaveTimer();
        };

        // Set initial state from link data
        Loaded += (s, e) =>
        {
            NoteNameTextBox.Focus();
            ApplyBackgroundColor(_viewModel.BackgroundColor);
            ApplyFontColor(_viewModel.FontColor);
            SelectComboByContent(FontCombo, _viewModel.FontFamily);
            SelectComboByContent(FontSizeCombo, _viewModel.FontSize.ToString());
            SetStickyNoteIcon();

            var doc = FlowDocumentSerializer.DeserializeFromXaml(link.Notes);
            if (doc != null)
            {
                NoteRichTextBox.Document = doc;
            }
            else
            {
                NoteRichTextBox.Document.Blocks.Clear();
                NoteRichTextBox.Document.Blocks.Add(new Paragraph(new Run(_viewModel.NoteContent ?? string.Empty)));
            }
            _viewModel.GetCurrentDocument = () => NoteRichTextBox.Document;
        };
    }

    private void SetStickyNoteIcon()
    {
        try
        {
            // Render a 📌 emoji as the window/taskbar icon
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
                var text = new FormattedText("📌", System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI Emoji"), 24, Brushes.Black,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text, new System.Windows.Point(2, 2));
            }
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                CreateBitmapFromBitmapSource(bmp), IntPtr.Zero, Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        }
        catch { }
    }

    private static IntPtr CreateBitmapFromBitmapSource(System.Windows.Media.Imaging.BitmapSource source)
    {
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
        using var ms = new System.IO.MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        using var bitmap = new System.Drawing.Bitmap(ms);
        return bitmap.GetHbitmap();
    }

    private void ApplyBackgroundColor(string hexColor)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            MainBorder.Background = new SolidColorBrush(color);
        }
        catch { }
    }

    private void ApplyFontColor(string hexColor)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            NoteRichTextBox.Foreground = new SolidColorBrush(color);
        }
        catch { }
    }

    private void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Tag?.ToString() == tag)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private void SelectComboByContent(ComboBox combo, string content)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Content?.ToString() == content)
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Toggle maximize on double-click
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void EditButton_Click(object sender, RoutedEventArgs e)
    {
        EditPanel.Visibility = EditPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void EditPanel_MouseLeave(object sender, MouseEventArgs e)
    {
        EditPanel.Visibility = Visibility.Collapsed;
    }

    private void BgSwatch_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel == null) return;
        if (sender is FrameworkElement el && el.Tag is string hex)
        {
            _viewModel.BackgroundColor = hex;
        }
    }

    private void BgSwatchCustom_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel == null) return;
        var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var current = (Color)ColorConverter.ConvertFromString(_viewModel.BackgroundColor);
            dlg.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
        }
        catch { }
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _viewModel.BackgroundColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        }
    }

    private void FontColorSwatch_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel == null) return;
        if (sender is FrameworkElement el && el.Tag is string hex)
        {
            _viewModel.FontColor = hex;
        }
    }

    private void FontColorSwatchCustom_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel == null) return;
        var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var current = (Color)ColorConverter.ConvertFromString(_viewModel.FontColor);
            dlg.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
        }
        catch { }
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _viewModel.FontColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        }
    }

    private void FontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel == null) return;
        if (FontCombo.SelectedItem is ComboBoxItem item && item.Content is string fontName)
        {
            _viewModel.FontFamily = fontName;
        }
    }

    private void FontSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel == null) return;
        if (FontSizeCombo.SelectedItem is ComboBoxItem item && item.Content is string sizeStr
            && double.TryParse(sizeStr, out var size))
        {
            _viewModel.FontSize = size;
        }
    }

    private void OnCloseRequested()
    {
        _viewModel.CloseRequested -= OnCloseRequested;
        Close();
    }

    private void SubscribeToDataChanges()
    {
        _changeNotifier = (App.Current as App)?.Services?.GetService<IDataChangeNotifier>();
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged += OnLinkChanged;
    }

    private void OnLinkChanged(object? sender, LinkChangedEventArgs e)
    {
        if (e.LinkId != _viewModel.LinkId) return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.Kind == DataChangeKind.Deleted)
            {
                Close();
            }
            else if (e.Link != null)
            {
                _viewModel.ApplyExternalUpdate(e.Link);
            }
        }));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_changeNotifier != null)
            _changeNotifier.LinkChanged -= OnLinkChanged;

        // Auto-save on close
        _autoSaveTimer.Stop();
        _viewModel.AutoSave();
        base.OnClosing(e);
    }

    private void RestartAutoSaveTimer()
    {
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    // ── Pin (always-on-top) ─────────────────────────────────────────────────

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.IsPinned = !_viewModel.IsPinned;
        Topmost = _viewModel.IsPinned;
        UpdatePinButtonVisual();
    }

    private void UpdatePinButtonVisual()
    {
        PinButton.Opacity = _viewModel.IsPinned ? 1.0 : 0.5;
    }

    // ── Formatting toolbar ───────────────────────────────────────────────────

    private void NoteRichTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RestartAutoSaveTimer();
    }

    private void BoldButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteRichTextBox.Selection;
        if (selection == null) return;
        var weight = selection.GetPropertyValue(TextElement.FontWeightProperty);
        if (weight != DependencyProperty.UnsetValue && (FontWeight)weight == FontWeights.Bold)
            selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
        else
            selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
        RestartAutoSaveTimer();
    }

    private void ItalicButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteRichTextBox.Selection;
        if (selection == null) return;
        var style = selection.GetPropertyValue(TextElement.FontStyleProperty);
        if (style != DependencyProperty.UnsetValue && (FontStyle)style == FontStyles.Italic)
            selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Normal);
        else
            selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Italic);
        RestartAutoSaveTimer();
    }

    private void UnderlineButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteRichTextBox.Selection;
        if (selection == null) return;
        var decorations = selection.GetPropertyValue(Inline.TextDecorationsProperty);
        if (decorations != DependencyProperty.UnsetValue && decorations == TextDecorations.Underline)
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, null);
        else
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, TextDecorations.Underline);
        RestartAutoSaveTimer();
    }

    private void StrikethroughButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteRichTextBox.Selection;
        if (selection == null) return;
        var decorations = selection.GetPropertyValue(Inline.TextDecorationsProperty);
        if (decorations != DependencyProperty.UnsetValue && decorations == TextDecorations.Strikethrough)
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, null);
        else
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, TextDecorations.Strikethrough);
        RestartAutoSaveTimer();
    }

    private static readonly SolidColorBrush HighlightBrush = new(Color.FromRgb(0xFF, 0xF0, 0x66));

    private void HighlightButton_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteRichTextBox.Selection;
        if (selection == null) return;
        var bg = selection.GetPropertyValue(TextElement.BackgroundProperty);
        if (bg != DependencyProperty.UnsetValue && bg is SolidColorBrush existing && existing.Color == HighlightBrush.Color)
            selection.ApplyPropertyValue(TextElement.BackgroundProperty, null);
        else
            selection.ApplyPropertyValue(TextElement.BackgroundProperty, HighlightBrush);
        RestartAutoSaveTimer();
    }

    private void BulletsButton_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleBullets.Execute(null, NoteRichTextBox);
        RestartAutoSaveTimer();
    }

    private void NumberingButton_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleNumbering.Execute(null, NoteRichTextBox);
        RestartAutoSaveTimer();
    }

    // ── Checklist ────────────────────────────────────────────────────────────
    //
    // Checklist items are a plain text glyph ("☐ "/"☑ ") at the start of a paragraph, not an
    // embedded CheckBox control. WPF's XamlPackage save format (used to persist NoteRichTextBox's
    // FlowDocument) silently drops embedded UIElements on serialize — a live CheckBox renders and
    // toggles fine while the note is open, but vanishes the moment it's saved and reloaded. Plain
    // text + character formatting round-trips through XamlPackage natively, so the glyph approach
    // is what actually survives autosave/reopen.

    private const string UncheckedGlyph = "☐ ";
    private const string CheckedGlyph = "☑ ";

    private void ChecklistButton_Click(object sender, RoutedEventArgs e)
    {
        InsertChecklistItem();
    }

    private void NoteRichTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        var paragraph = NoteRichTextBox.CaretPosition.Paragraph;
        if (!IsChecklistParagraph(paragraph, out _)) return;

        e.Handled = true;
        InsertBlankChecklistItemAfter(paragraph!);
    }

    private void NoteRichTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var position = NoteRichTextBox.GetPositionFromPoint(e.GetPosition(NoteRichTextBox), snapToText: true);
        if (position == null) return;
        if (!IsChecklistParagraph(position.Paragraph, out var glyphRun)) return;

        // Only toggle when the click actually landed on the glyph itself, not the item's text.
        if (position.CompareTo(glyphRun!.ContentStart) < 0 || position.CompareTo(glyphRun.ContentEnd) > 0) return;

        ToggleChecklistParagraph(position.Paragraph!, glyphRun);
        e.Handled = true;
    }

    private static bool IsChecklistParagraph(Paragraph? paragraph, out Run? glyphRun)
    {
        glyphRun = paragraph?.Inlines.FirstInline as Run;
        return glyphRun != null && (glyphRun.Text == UncheckedGlyph || glyphRun.Text == CheckedGlyph);
    }

    private void ToggleChecklistParagraph(Paragraph paragraph, Run glyphRun)
    {
        var isNowChecked = glyphRun.Text == UncheckedGlyph;
        glyphRun.Text = isNowChecked ? CheckedGlyph : UncheckedGlyph;

        foreach (var inline in paragraph.Inlines)
        {
            if (inline == glyphRun) continue;

            if (isNowChecked)
            {
                inline.TextDecorations = TextDecorations.Strikethrough;
                inline.Foreground = new SolidColorBrush(Color.FromArgb(140, 130, 130, 130));
            }
            else
            {
                inline.ClearValue(Inline.TextDecorationsProperty);
                inline.ClearValue(TextElement.ForegroundProperty);
            }
        }

        RestartAutoSaveTimer();
    }

    private void InsertChecklistItem()
    {
        // Toolbar button: convert the current line's existing text into a checklist item
        // (stripping a leading "-"/"•" bullet so existing dash-style to-do lines convert cleanly).
        var currentParagraph = NoteRichTextBox.CaretPosition.Paragraph;
        var existingText = currentParagraph != null
            ? StripBulletPrefix(new TextRange(currentParagraph.ContentStart, currentParagraph.ContentEnd).Text)
            : string.Empty;

        var newParagraph = BuildChecklistParagraph(existingText);
        ReplaceParagraph(currentParagraph, newParagraph);

        NoteRichTextBox.CaretPosition = newParagraph.ContentEnd;
        NoteRichTextBox.Focus();
        RestartAutoSaveTimer();
    }

    private void InsertBlankChecklistItemAfter(Paragraph current)
    {
        var newParagraph = BuildChecklistParagraph(string.Empty);
        NoteRichTextBox.Document.Blocks.InsertAfter(current, newParagraph);
        NoteRichTextBox.CaretPosition = newParagraph.ContentStart;
        NoteRichTextBox.Focus();
        RestartAutoSaveTimer();
    }

    private static Paragraph BuildChecklistParagraph(string text)
    {
        var paragraph = new Paragraph(new Run(UncheckedGlyph)) { Margin = new Thickness(0) };
        if (!string.IsNullOrEmpty(text))
            paragraph.Inlines.Add(new Run(text));
        return paragraph;
    }

    private void ReplaceParagraph(Paragraph? current, Paragraph replacement)
    {
        if (current != null)
        {
            NoteRichTextBox.Document.Blocks.InsertAfter(current, replacement);
            NoteRichTextBox.Document.Blocks.Remove(current);
        }
        else
        {
            NoteRichTextBox.Document.Blocks.Add(replacement);
        }
    }

    private static string StripBulletPrefix(string text)
    {
        text = text.Trim();
        if (text.StartsWith("- ")) return text[2..];
        if (text.StartsWith("-")) return text[1..].TrimStart();
        if (text.StartsWith("•")) return text[1..].TrimStart();
        return text;
    }
}
