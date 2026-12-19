using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinWork.Core.Services;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class WeatherWidgetWindow : Window
{
    private readonly WeatherService _weather;
    private readonly ISettingsService _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(45) };
    private readonly CancellationTokenSource _lifetime = new();
    private string _city = "";
    private string _unit = "C";
    private WeatherForecast? _forecast;
    private bool _busy;

    public WeatherWidgetWindow(WeatherService weather, ISettingsService settings)
    {
        InitializeComponent();
        _weather = weather;
        _settings = settings;
        WindowTracking.Track(this, "Weather");
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _city = await _settings.GetSettingAsync("Weather.City") ?? "";
            _unit = await _settings.GetSettingAsync("Weather.Unit") == "F" ? "F" : "C";
            CityBox.Text = _city;
            UnitButton.Content = "°" + _unit;
            var color = (Color)ColorConverter.ConvertFromString(await _settings.GetBackgroundColorAsync());
            color.A = (byte)(255 * Math.Clamp(await _settings.GetBackgroundOpacityAsync(), 10, 100) / 100);
            MainBorder.Background = new SolidColorBrush(color);
            if (double.TryParse(await _settings.GetSettingAsync("Weather.Left"), NumberStyles.Float, CultureInfo.InvariantCulture, out var left)
                && double.TryParse(await _settings.GetSettingAsync("Weather.Top"), NumberStyles.Float, CultureInfo.InvariantCulture, out var top)
                && left >= SystemParameters.VirtualScreenLeft && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50
                && top >= SystemParameters.VirtualScreenTop && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50)
            {
                Left = left;
                Top = top;
            }
            WidgetDisplayMode.Apply(this, await _settings.GetWidgetModeAsync("Weather"));
            _timer.Start();
            await RefreshAsync();
        }
        catch (Exception ex) { FileLogger.LogException(ex, "Weather widget load"); }
    }

    private async Task RefreshAsync()
    {
        if (_busy || _lifetime.IsCancellationRequested) return;
        _busy = true;
        CityBox.IsEnabled = UnitButton.IsEnabled = false;
        try
        {
            if (string.IsNullOrWhiteSpace(_city))
            {
                _forecast = null;
                Render();
                return;
            }
            StatusLabel.Text = "Updating forecast…";
            _forecast = await _weather.GetForecastAsync(_city, _lifetime.Token);
            if (!_lifetime.IsCancellationRequested) Render();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Weather widget refresh");
            StatusLabel.Text = "Could not update weather. Try again later.";
        }
        finally
        {
            _busy = false;
            CityBox.IsEnabled = UnitButton.IsEnabled = true;
        }
    }

    private void Render()
    {
        LocationLabel.Text = _forecast?.Location ?? (string.IsNullOrWhiteSpace(_city) ? "Set your city" : _city);
        DaysList.ItemsSource = _forecast?.Days.Select((day, index) => new
        {
            Day = index == 0 && day.Date == DateOnly.FromDateTime(DateTime.UtcNow.AddSeconds(_forecast.UtcOffsetSeconds))
                ? "Today" : day.Date.ToString("ddd", CultureInfo.CurrentCulture),
            Icon = day.Condition switch
            {
                WeatherCondition.Clear => "\uE706",
                WeatherCondition.PartlyCloudy => "\u26C5",
                WeatherCondition.Cloudy => "\uE753",
                WeatherCondition.Fog => "\u2630",
                WeatherCondition.Drizzle or WeatherCondition.Rain => "\u2602",
                WeatherCondition.Snow => "\u2744",
                WeatherCondition.Thunder => "\u26A1",
                _ => "?"
            },
            Condition = day.Condition == WeatherCondition.Clear ? "Sunny"
                : day.Condition == WeatherCondition.PartlyCloudy ? "Partly cloudy" : day.Condition.ToString(),
            Temperatures = $"{WeatherService.ConvertTemperature(day.MaximumCelsius, _unit):0}° / {WeatherService.ConvertTemperature(day.MinimumCelsius, _unit):0}°",
            Highlight = day.Date == DateOnly.FromDateTime(DateTime.UtcNow.AddSeconds(_forecast.UtcOffsetSeconds)) ? "#220A84FF" : "Transparent"
        }).ToArray();
        StatusLabel.Text = _forecast != null
            ? $"High / low · °{_unit} · Updated {_forecast.FetchedAt.ToLocalTime():g}"
            : string.IsNullOrWhiteSpace(_city) ? "Enter a city to see seven days, including today."
            : "No forecast available. Check the city name or try again later.";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _city = CityBox.Text.Trim();
        await _settings.SetSettingAsync("Weather.City", _city);
        await RefreshAsync();
    }

    private void City_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Save_Click(sender, e); }
    }

    private async void Unit_Click(object sender, RoutedEventArgs e)
    {
        _unit = _unit == "C" ? "F" : "C";
        await _settings.SetSettingAsync("Weather.Unit", _unit);
        UnitButton.Content = "°" + _unit;
        Render();
    }

    private async void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Do not start a drag from the close button.
        if (e.OriginalSource is not System.Windows.Controls.TextBlock) return;
        DragMove();
        await _settings.SetSettingAsync("Weather.Left", Left.ToString(CultureInfo.InvariantCulture));
        await _settings.SetSettingAsync("Weather.Top", Top.ToString(CultureInfo.InvariantCulture));
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Attribution_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _lifetime.Cancel();
        base.OnClosed(e);
    }
}
