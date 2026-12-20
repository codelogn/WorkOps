using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace WinWork.Core.Services;

public enum WeatherCondition { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Thunder, Unknown }

public sealed record WeatherDay(DateOnly Date, double MaximumCelsius, double MinimumCelsius, WeatherCondition Condition);
public sealed record WeatherForecast(string City, string Location, DateTimeOffset FetchedAt, int UtcOffsetSeconds, IReadOnlyList<WeatherDay> Days, WeatherCurrent? Current = null);

public sealed record WeatherCurrent(double TemperatureCelsius, double ApparentCelsius, WeatherCondition Condition)
{
    public string Describe(string unit) =>
        $"Now {WeatherService.ConvertTemperature(TemperatureCelsius, unit):0}°{unit}, " +
        (Condition == WeatherCondition.PartlyCloudy ? "Partly cloudy" : Condition.ToString()) +
        $", feels like {WeatherService.ConvertTemperature(ApparentCelsius, unit):0}°{unit}";
}

/// <summary>Seven local calendar days from Open-Meteo, cached for 45 minutes and across app restarts.
/// Temperatures stay in Celsius internally so unit changes never require another request.</summary>
public sealed class WeatherService(HttpClient http, ISettingsService settings)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WeatherForecast? _cached;

    public async Task<WeatherForecast?> GetForecastAsync(string city, CancellationToken cancellationToken = default)
    {
        city = city.Trim();
        if (city.Length == 0) return null;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cached == null)
            {
                try
                {
                    _cached = JsonSerializer.Deserialize<WeatherForecast>(
                        await settings.GetSettingAsync("Weather.Cache") ?? "");
                }
                catch (JsonException) { }
                if (_cached?.Days == null || _cached.Days.Count != 7) _cached = null;
            }
            var cached = string.Equals(_cached?.City, city, StringComparison.OrdinalIgnoreCase) ? _cached : null;
            var now = DateTimeOffset.UtcNow;
            if (cached?.Days.Count == 7 && now - cached.FetchedAt < TimeSpan.FromMinutes(45)
                && cached.Days[0].Date == DateOnly.FromDateTime(now.UtcDateTime.AddSeconds(cached.UtcOffsetSeconds)))
                return cached;

            try
            {
                using var geo = JsonDocument.Parse(await http.GetStringAsync(
                    $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1", cancellationToken));
                if (!geo.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
                    return cached;
                var place = results[0];
                var latitude = place.GetProperty("latitude").GetDouble().ToString(CultureInfo.InvariantCulture);
                var longitude = place.GetProperty("longitude").GetDouble().ToString(CultureInfo.InvariantCulture);
                using var forecast = JsonDocument.Parse(await http.GetStringAsync(
                    $"https://api.open-meteo.com/v1/forecast?latitude={latitude}&longitude={longitude}&current=temperature_2m,apparent_temperature,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=7", cancellationToken));
                var root = forecast.RootElement;
                var daily = root.GetProperty("daily");
                var dates = daily.GetProperty("time");
                var max = daily.GetProperty("temperature_2m_max");
                var min = daily.GetProperty("temperature_2m_min");
                var codes = daily.GetProperty("weather_code");
                if (dates.GetArrayLength() != 7 || max.GetArrayLength() != 7
                    || min.GetArrayLength() != 7 || codes.GetArrayLength() != 7)
                    return cached;
                var days = Enumerable.Range(0, 7).Select(i => new WeatherDay(
                    DateOnly.ParseExact(dates[i].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    max[i].GetDouble(), min[i].GetDouble(), GetCondition(codes[i].GetInt32()))).ToArray();
                var location = place.GetProperty("name").GetString() ?? city;
                if (place.TryGetProperty("country", out var country)) location += $", {country.GetString()}";
                _cached = new WeatherForecast(city, location, now, root.GetProperty("utc_offset_seconds").GetInt32(), days, ParseCurrent(root));
                // A storage problem must not discard a successful network result.
                try { await settings.SetSettingAsync("Weather.Cache", JsonSerializer.Serialize(_cached)); }
                catch { }
                return _cached;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
                or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException or OverflowException)
            {
                return cached;
            }
        }
        finally { _gate.Release(); }
    }

    // Optional current data must never discard an otherwise valid daily forecast.
    private static WeatherCurrent? ParseCurrent(JsonElement root)
    {
        if (!root.TryGetProperty("current", out var current) || current.ValueKind != JsonValueKind.Object)
            return null;
        if (!current.TryGetProperty("temperature_2m", out var temperature)
            || temperature.ValueKind != JsonValueKind.Number) return null;
        var actual = temperature.GetDouble();
        if (!double.IsFinite(actual)) return null;
        if (!current.TryGetProperty("apparent_temperature", out var apparent)
            || apparent.ValueKind != JsonValueKind.Number) return null;
        var feels = apparent.GetDouble();
        if (!double.IsFinite(feels)) return null;
        if (!current.TryGetProperty("weather_code", out var code)
            || code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var wmo)) return null;
        return new WeatherCurrent(actual, feels, GetCondition(wmo));
    }

    public static WeatherCondition GetCondition(int code) => code switch
    {
        0 => WeatherCondition.Clear,
        1 or 2 => WeatherCondition.PartlyCloudy,
        3 => WeatherCondition.Cloudy,
        45 or 48 => WeatherCondition.Fog,
        51 or 53 or 55 or 56 or 57 => WeatherCondition.Drizzle,
        61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => WeatherCondition.Rain,
        71 or 73 or 75 or 77 or 85 or 86 => WeatherCondition.Snow,
        95 or 96 or 99 => WeatherCondition.Thunder,
        _ => WeatherCondition.Unknown
    };

    public static double ConvertTemperature(double celsius, string unit) =>
        unit == "F" ? celsius * 9 / 5 + 32 : celsius;

    public static string DefaultUnit(CultureInfo culture)
    {
        if (culture.Equals(CultureInfo.InvariantCulture)) return "C";
        try { return new RegionInfo(culture.Name).TwoLetterISORegionName == "US" ? "F" : "C"; }
        catch (ArgumentException) { return "C"; }
    }
}
