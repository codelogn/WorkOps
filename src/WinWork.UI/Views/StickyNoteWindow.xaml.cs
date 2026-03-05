using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.UI.ViewModels;
using WinWork.Models;
using WinWork.Core.Interfaces;

namespace WinWork.UI.Views;

public partial class StickyNoteWindow : Window
{
    private readonly StickyNoteViewModel _viewModel;
    private readonly DispatcherTimer _autoSaveTimer;

    public StickyNoteWindow(ILinkService linkService, Link link)
    {
        InitializeComponent();

        _viewModel = new StickyNoteViewModel(linkService, link);
        DataContext = _viewModel;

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
            // Restart auto-save timer on any property change
            _autoSaveTimer.Stop();
            _autoSaveTimer.Start();
        };

        // Set initial state from link data
        Loaded += (s, e) =>
        {
            NoteNameTextBox.Focus();
            ApplyBackgroundColor(_viewModel.BackgroundColor);
            SelectComboByTag(ColorCombo, _viewModel.BackgroundColor);
            SelectComboByContent(FontCombo, _viewModel.FontFamily);
            SelectComboByContent(FontSizeCombo, _viewModel.FontSize.ToString());
            SetStickyNoteIcon();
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

    private void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        ToolbarPanel.Visibility = Visibility.Visible;
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        ToolbarPanel.Visibility = Visibility.Collapsed;
    }

    private void ColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel == null) return;
        if (ColorCombo.SelectedItem is ComboBoxItem item && item.Tag is string hex)
        {
            _viewModel.BackgroundColor = hex;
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

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Auto-save on close
        _autoSaveTimer.Stop();
        if (_viewModel.HasUnsavedChanges)
        {
            _viewModel.AutoSave();
        }
        base.OnClosing(e);
    }
}
