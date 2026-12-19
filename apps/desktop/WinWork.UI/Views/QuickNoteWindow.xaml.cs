using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class QuickNoteWindow : Window
{
    private readonly QuickNoteService _notes;
    private readonly ISettingsService _settings;
    private readonly DispatcherTimer _savedTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _expanded;
    private bool _saving;
    private bool _initialized;

    public QuickNoteWindow(QuickNoteService notes, ISettingsService settings)
    {
        _notes = notes;
        _settings = settings;
        InitializeComponent();
        _savedTimer.Tick += (_, _) =>
        {
            _savedTimer.Stop();
            StatusText.Text = "Ctrl+Enter or Ctrl+S to save";
        };
        Loaded += async (_, _) =>
        {
            if (!_initialized)
            {
                try
                {
                    _expanded = bool.TryParse(await _settings.GetSettingAsync("QuickNotes.Expanded"), out var expanded) && expanded;
                    ApplySize();
                    if (double.TryParse(await _settings.GetSettingAsync("QuickNotes.Left"), NumberStyles.Float, CultureInfo.InvariantCulture, out var left) &&
                        double.TryParse(await _settings.GetSettingAsync("QuickNotes.Top"), NumberStyles.Float, CultureInfo.InvariantCulture, out var top) &&
                        double.IsFinite(left) && double.IsFinite(top))
                    {
                        Left = left;
                        Top = top;
                    }
                    KeepOnScreen();
                    var color = (Color)ColorConverter.ConvertFromString(await _settings.GetBackgroundColorAsync());
                    color.A = (byte)(255 * Math.Clamp(await _settings.GetBackgroundOpacityAsync(), 10, 100) / 100);
                    MainBorder.Background = new SolidColorBrush(color);
                    WidgetDisplayMode.Apply(this, await _settings.GetWidgetModeAsync("QuickNotes"));
                }
                catch (Exception ex)
                {
                    FileLogger.LogException(ex, "Could not restore Quick Notes appearance or position");
                }
                _initialized = true;
            }
            NoteText.Focus();
        };
        Closed += (_, _) => _savedTimer.Stop();
    }

    private void ApplySize()
    {
        Width = _expanded ? 680 : 380;
        Height = _expanded ? 520 : 240;
        SizeButton.Content = _expanded ? "Compact" : "Expand";
    }

    private void KeepOnScreen()
    {
        // Preserve negative coordinates on monitors to the left/above the primary monitor.
        var scale = VisualTreeHelper.GetDpi(this);
        var screen = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
            (int)(Left * scale.DpiScaleX), (int)(Top * scale.DpiScaleY),
            (int)(Width * scale.DpiScaleX), (int)(Height * scale.DpiScaleY)));
        var area = screen.WorkingArea;
        Left = Math.Clamp(Left, area.Left / scale.DpiScaleX,
            Math.Max(area.Left / scale.DpiScaleX, area.Right / scale.DpiScaleX - Width));
        Top = Math.Clamp(Top, area.Top / scale.DpiScaleY,
            Math.Max(area.Top / scale.DpiScaleY, area.Bottom / scale.DpiScaleY - Height));
    }

    private async Task SaveStateAsync()
    {
        try
        {
            await _settings.SetSettingAsync("QuickNotes.Left", Left.ToString(CultureInfo.InvariantCulture));
            await _settings.SetSettingAsync("QuickNotes.Top", Top.ToString(CultureInfo.InvariantCulture));
            await _settings.SetSettingAsync("QuickNotes.Expanded", _expanded.ToString());
        }
        catch (Exception ex) { FileLogger.LogException(ex, "Could not save Quick Notes position"); }
    }

    private async void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not TextBlock && e.OriginalSource is not Grid) return;
        DragMove();
        await SaveStateAsync();
    }

    private async void ToggleSize_Click(object sender, RoutedEventArgs e)
    {
        _expanded = !_expanded;
        ApplySize();
        KeepOnScreen();
        await SaveStateAsync();
        NoteText.Focus();
    }

    private async void Hide_Click(object sender, RoutedEventArgs e)
    {
        Hide(); // Keep unsaved text until the application exits.
        await SaveStateAsync();
    }

    private void NoteText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (StatusText == null) return; // TextBox can raise this during InitializeComponent.
        _savedTimer.Stop();
        StatusText.Text = "Ctrl+Enter or Ctrl+S to save";
    }

    private async void NoteText_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.Enter || e.Key == Key.S))
        {
            e.Handled = true;
            await SaveNoteAsync();
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await SaveNoteAsync();

    private async Task SaveNoteAsync()
    {
        if (_saving) return;
        if (string.IsNullOrWhiteSpace(NoteText.Text))
        {
            StatusText.Text = "Type or paste a note first.";
            NoteText.Focus();
            return;
        }
        _saving = true;
        SaveButton.IsEnabled = false;
        NoteText.IsReadOnly = true;
        try
        {
            await _notes.SaveAsync(NoteText.Text);
            NoteText.Clear();
            StatusText.Text = "Saved to Quick Notes";
            _savedTimer.Start();
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Quick note save failed");
            StatusText.Text = "Could not save. Your text is kept. Try again.";
        }
        finally
        {
            _saving = false;
            SaveButton.IsEnabled = true;
            NoteText.IsReadOnly = false;
            NoteText.Focus();
        }
    }
}
