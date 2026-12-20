using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinWork.Core.Services;

namespace WorkOps.Mac.Views;

public sealed class WeatherWindow : GlassWindow
{
    private readonly MacWorkspace _workspace;
    private readonly StackPanel _days = new() { Spacing = 0 };
    private readonly TextBlock _place = Ui.Text("Choose a city in Settings.", 14, Ui.Muted);
    public WeatherWindow(MacWorkspace workspace)
    {
        _workspace = workspace;
        Title = "Weather"; Width = 430; Height = 600;
        Content = Frame("The week ahead", "Seven days, including today.", Ui.Stack(_place, Ui.Rule(), _days),
            Ui.Button("Refresh forecast", () => _ = Run(RefreshAsync)));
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
        if (forecast == null) { Status.Text = "Forecast unavailable. Check the city and your connection."; return; }
        _place.Text = forecast.Location;
        var index = 0;
        foreach (var day in forecast.Days.Take(7))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("100,*,120"), Margin = new Thickness(0, 12) };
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
    public static string ConditionIcon(WeatherCondition condition) => condition switch
    {
        WeatherCondition.Clear => "☀", WeatherCondition.PartlyCloudy => "⛅",
        WeatherCondition.Cloudy => "☁", WeatherCondition.Fog => "≋",
        WeatherCondition.Drizzle or WeatherCondition.Rain => "☂",
        WeatherCondition.Snow => "❄", WeatherCondition.Thunder => "ϟ", _ => "?"
    };
}
