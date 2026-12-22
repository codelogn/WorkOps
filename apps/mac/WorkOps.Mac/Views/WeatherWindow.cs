using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Threading;
using System.Globalization;
using Avalonia.Media;
using WinWork.Core.Services;

namespace WorkOps.Mac.Views;

public sealed class WeatherWindow : GlassWindow
{
    protected override bool IsWidget => true;
    private readonly MacWorkspace _workspace;
    private readonly StackPanel _days = new() { Spacing = 0 };
    private readonly TextBlock _place = Ui.Text("Choose a city in Settings.", 14, Ui.Muted);
    private readonly TextBlock _current = Ui.Text("", 12, Ui.Muted);
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool _currentPinned;
    private bool _positionRestored;
    private Grid? _today;
    private Grid? _pressedToday;
    private PixelPoint _pressPosition;
    private string? _currentDescription;

    public WeatherWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "Weather"; Width = 430; Height = 600;
        Content = Frame("The week ahead", "Seven days, including today.", Ui.Stack(_place, _current, Ui.Rule(), _days),
            Ui.Button("Refresh forecast", () => _ = Run(RefreshAsync)));
        _current.IsVisible = false;
        // Transparent panels participate in hit testing, including the empty space.
        ((Control)Content!).SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        Opened += async (_, _) =>
        {
            try { await RestorePositionAsync(); }
            catch (Exception ex) { Status.Text = ex.Message; }
        };
        PositionChanged += (_, _) =>
        {
            if (!_positionRestored) return;
            _saveTimer.Stop();
            _saveTimer.Start();
        };
        _saveTimer.Tick += async (_, _) => { _saveTimer.Stop(); await SavePositionSafelyAsync(); };
        Closed += async (_, _) => { _saveTimer.Stop(); if (_positionRestored) await SavePositionSafelyAsync(); };
        AddHandler(PointerPressedEvent, BackgroundPressed);
        AddHandler(PointerReleasedEvent, BackgroundReleased);
    }
    public async Task RefreshAsync()
    {
        var preferences = await _workspace.ReadPreferencesAsync();
        if (string.IsNullOrWhiteSpace(preferences.City)) { _place.Text = "Choose a city in Settings."; return; }
        Status.Text = "Updating…";
        var forecast = await _workspace.ReadWeatherAsync(preferences.City);
        DisplayForecast(forecast, preferences.Unit);
    }
    public void DisplayForecast(WeatherForecast? forecast, string unit)
    {
        _days.Children.Clear();
        _today = null;
        _currentDescription = forecast?.Current?.Describe(unit);
        ToolTip.SetTip(this, _currentDescription);
        UpdateCurrent();
        if (forecast == null) { Status.Text = "Forecast unavailable. Check the city and your connection."; return; }
        _place.Text = forecast.Location;
        var index = 0;
        foreach (var day in forecast.Days.Take(7))
        {
            var row = new Grid { Background = Brushes.Transparent, ColumnDefinitions = new ColumnDefinitions("100,*,120"), Margin = new Thickness(0, 12) };
            if (index == 0) _today = row;
            row.Children.Add(Ui.Text(index++ == 0 ? "Today" : day.Date.ToString("ddd, MMM d"), 14));
            var icon = Ui.Text(ConditionIcon(day.Condition) + "  " + (day.Condition == WeatherCondition.PartlyCloudy ? "Partly cloudy" : day.Condition.ToString()), 13, Ui.Muted);
            Grid.SetColumn(icon, 1); row.Children.Add(icon);
            var temperature = Ui.Text($"{WeatherService.ConvertTemperature(day.MinimumCelsius, unit):0}° / " +
                $"{WeatherService.ConvertTemperature(day.MaximumCelsius, unit):0}°{unit}", 14);
            temperature.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(temperature, 2); row.Children.Add(temperature);
            _days.Children.Add(row);
        }
        Status.Text = $"Open-Meteo · updated {forecast.FetchedAt.ToLocalTime():t}" +
            (DateTimeOffset.UtcNow - forecast.FetchedAt > TimeSpan.FromMinutes(45) ? " · cached/offline" : "");
    }
    private void UpdateCurrent()
    {
        _current.Text = _currentDescription;
        _current.IsVisible = _currentPinned && _currentDescription != null;
    }

    private void BackgroundPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var control = e.Source as Control;
        var ancestors = control?.GetSelfAndVisualAncestors().OfType<Control>().ToArray() ?? [];
        if (ancestors.Any(item => item is Button or TextBox or SelectingItemsControl)) return;
        _pressedToday = ancestors.Contains(_today) ? _today : null;
        _pressPosition = Position;
        BeginMoveDrag(e);
        e.Handled = true;
    }

    private void BackgroundReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left && _pressedToday != null
            && Math.Abs(Position.X - _pressPosition.X) < 4 && Math.Abs(Position.Y - _pressPosition.Y) < 4)
        {
            _currentPinned = !_currentPinned;
            UpdateCurrent();
        }
        _pressedToday = null;
    }

    public async Task RestorePositionAsync()
    {
        if (int.TryParse(await _workspace.ReadSettingAsync("Mac.Weather.Left"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var left)
            && int.TryParse(await _workspace.ReadSettingAsync("Mac.Weather.Top"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var top))
            Position = new PixelPoint(left, top);
        ClampPosition();
        _positionRestored = true;
    }

    private void ClampPosition()
    {
        // Avalonia's Position and Screen.WorkingArea are both physical pixels.
        var position = WidgetPlacement.Clamp(Position.X, Position.Y,
            Bounds.Width * RenderScaling, Bounds.Height * RenderScaling,
            Screens.All.Select(screen => new WidgetArea(screen.WorkingArea.X, screen.WorkingArea.Y,
                screen.WorkingArea.Width, screen.WorkingArea.Height)));
        Position = new PixelPoint((int)Math.Round(position.Left), (int)Math.Round(position.Top));
    }

    private async Task SavePositionSafelyAsync()
    {
        try { await SavePositionAsync(); }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    public async Task SavePositionAsync()
    {
        ClampPosition();
        await _workspace.SetSettingAsync("Mac.Weather.Left", Position.X.ToString(CultureInfo.InvariantCulture));
        await _workspace.SetSettingAsync("Mac.Weather.Top", Position.Y.ToString(CultureInfo.InvariantCulture));
    }

    public static string ConditionIcon(WeatherCondition condition) => condition switch
    {
        WeatherCondition.Clear => "☀", WeatherCondition.PartlyCloudy => "⛅",
        WeatherCondition.Cloudy => "☁", WeatherCondition.Fog => "≋",
        WeatherCondition.Drizzle or WeatherCondition.Rain => "☂",
        WeatherCondition.Snow => "❄", WeatherCondition.Thunder => "ϟ", _ => "?"
    };
}
