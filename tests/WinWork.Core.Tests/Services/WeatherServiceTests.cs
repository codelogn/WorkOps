using System.Globalization;
using System.Net;
using System.Text.Json;
using Moq;
using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class WeatherServiceTests
{

    [Theory]
    [InlineData("current-valid", true)]
    [InlineData("current-unknown", true)]
    [InlineData("current-missing", false)]
    [InlineData("current-null", false)]
    [InlineData("current-wrong-shape", false)]
    [InlineData("current-empty", false)]
    [InlineData("current-temperature-null", false)]
    [InlineData("current-temperature-string", false)]
    [InlineData("current-apparent-missing", false)]
    [InlineData("current-apparent-null", false)]
    [InlineData("current-apparent-string", false)]
    [InlineData("current-code-missing", false)]
    [InlineData("current-code-null", false)]
    [InlineData("current-code-fraction", false)]
    [InlineData("current-code-overflow", false)]
    [InlineData("current-temperature-infinity", false)]
    [InlineData("current-apparent-infinity", false)]
    public async Task GetForecast_CurrentFixture_PreservesDailyForecast(string name, bool hasCurrent)
    {
        var assembly = typeof(WeatherServiceTests).Assembly;
        using var reader = new StreamReader(assembly.GetManifestResourceStream(
            assembly.GetManifestResourceNames().Single(n => n.EndsWith(name + ".json")))!);
        var handler = new Handler(Geo, await reader.ReadToEndAsync());
        var settings = Settings();
        var forecast = await new WeatherService(new HttpClient(handler), settings.Object).GetForecastAsync("London");
        Assert.NotNull(forecast);
        Assert.Equal(7, forecast.Days.Count);
        Assert.Equal(hasCurrent, forecast.Current != null);
        Assert.Contains("current=temperature_2m,apparent_temperature,weather_code", handler.Requests[1].Query);
        if (name == "current-valid")
        {
            Assert.Equal(new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy), forecast.Current);
            settings.Verify(s => s.SetSettingAsync("Weather.Cache",
                It.Is<string>(cache => cache.Contains("\"TemperatureCelsius\":12"))), Times.Once);
        }
        if (name == "current-unknown") Assert.Equal(WeatherCondition.Unknown, forecast.Current!.Condition);
    }

    [Theory]
    [InlineData("C", "Now 12°C, Partly cloudy, feels like 9°C")]
    [InlineData("F", "Now 54°F, Partly cloudy, feels like 48°F")]
    public void Describe_CurrentWeather_UsesSelectedUnit(string unit, string expected)
        => Assert.Equal(expected, new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy).Describe(unit));

    [Fact]
    public void Describe_OtherCondition_UsesConditionName()
        => Assert.Contains("Rain", new WeatherCurrent(1, -2, WeatherCondition.Rain).Describe("C"));

    [Fact]
    public async Task GetForecast_PersistedCurrent_RetainsCurrentAcrossRestart()
    {
        var days = Enumerable.Range(0, 7).Select(i => new WeatherDay(
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(i)), 10, 1, WeatherCondition.Clear)).ToArray();
        var cached = new WeatherForecast("London", "London", DateTimeOffset.UtcNow, 0, days,
            new WeatherCurrent(12, 9, WeatherCondition.PartlyCloudy));
        var handler = new Handler();
        var forecast = await new WeatherService(new HttpClient(handler), Settings(JsonSerializer.Serialize(cached)).Object)
            .GetForecastAsync("London");
        Assert.Equal(cached.Current, forecast!.Current);
        Assert.Empty(handler.Requests);
    }

    private const string Geo = """{"results":[{"name":"London","country":"United Kingdom","latitude":51.5,"longitude":-0.12}]}""";

    private static string Forecast(int count = 7) => JsonSerializer.Serialize(new
    {
        utc_offset_seconds = 0,
        daily = new
        {
            time = Enumerable.Range(0, count).Select(i => DateTime.UtcNow.Date.AddDays(i).ToString("yyyy-MM-dd")),
            weather_code = Enumerable.Range(0, count).Select(_ => 3),
            temperature_2m_max = Enumerable.Range(0, count).Select(_ => 12.5),
            temperature_2m_min = Enumerable.Range(0, count).Select(_ => -2.0)
        }
    });

    private sealed class Handler(params string[] responses) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            if (Requests.Count > responses.Length) throw new HttpRequestException("offline");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responses[Requests.Count - 1])
            });
        }
    }

    private static Mock<ISettingsService> Settings(string? cache = null)
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        settings.Setup(s => s.GetSettingAsync("Weather.Cache")).ReturnsAsync(cache);
        settings.Setup(s => s.SetSettingAsync("Weather.Cache", It.IsAny<string>())).ReturnsAsync(true);
        return settings;
    }

    [Fact]
    public async Task GetForecast_ValidJson_ParsesSevenDaysAndCaches()
    {
        var handler = new Handler(Geo, Forecast());
        var settings = Settings();
        var service = new WeatherService(new HttpClient(handler), settings.Object);
        var forecast = await service.GetForecastAsync(" London ");
        Assert.NotNull(forecast);
        Assert.Equal("London, United Kingdom", forecast.Location);
        Assert.Equal(7, forecast.Days.Count);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), forecast.Days[0].Date);
        Assert.Equal(12.5, forecast.Days[0].MaximumCelsius);
        Assert.Equal(-2, forecast.Days[0].MinimumCelsius);
        Assert.Equal(WeatherCondition.Cloudy, forecast.Days[0].Condition);
        Assert.Same(forecast, await service.GetForecastAsync("london"));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("forecast_days=7", handler.Requests[1].Query);
        Assert.Contains("timezone=auto", handler.Requests[1].Query);
        settings.Verify(s => s.SetSettingAsync("Weather.Cache", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task GetForecast_EmptyCity_DoesNotRequest()
    {
        var handler = new Handler();
        Assert.Null(await new WeatherService(new HttpClient(handler), Settings().Object).GetForecastAsync(" "));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetForecast_CityWithSpecialCharacters_EncodesQuery()
    {
        var handler = new Handler(Geo, Forecast());
        await new WeatherService(new HttpClient(handler), Settings().Object).GetForecastAsync("A&B");
        Assert.Contains("name=A%26B", handler.Requests[0].Query);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"results":[]}""")]
    [InlineData("invalid")]
    public async Task GetForecast_UnknownOrMalformedCity_ReturnsNull(string json)
    {
        var handler = new Handler(json);
        Assert.Null(await new WeatherService(new HttpClient(handler), Settings().Object).GetForecastAsync("nowhere"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("""{"daily":{"time":[],"weather_code":[],"temperature_2m_max":[],"temperature_2m_min":[]}}""")]
    [InlineData("""{"daily":{"time":["2026-01-01"],"weather_code":[null],"temperature_2m_max":[null],"temperature_2m_min":[null]}}""")]
    public async Task GetForecast_MalformedForecast_ReturnsNull(string json)
    {
        Assert.Null(await new WeatherService(new HttpClient(new Handler(Geo, json)), Settings().Object).GetForecastAsync("London"));
    }

    [Fact]
    public async Task GetForecast_Offline_ReturnsPersistedStaleForecast()
    {
        var stale = new WeatherForecast("London", "London", DateTimeOffset.UtcNow.AddHours(-2), 0,
            Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(i)), 10, 1, WeatherCondition.Clear)).ToArray());
        var settings = Settings(JsonSerializer.Serialize(stale));
        var forecast = await new WeatherService(new HttpClient(new Handler()), settings.Object).GetForecastAsync("London");
        Assert.Equal(stale.FetchedAt, forecast!.FetchedAt);
        Assert.Equal(7, forecast.Days.Count);
    }

    [Fact]
    public async Task GetForecast_FreshPersistedCache_DoesNotRequest()
    {
        var days = Enumerable.Range(0, 7).Select(i => new WeatherDay(
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(i)), 10, 1, WeatherCondition.Clear)).ToArray();
        var cached = new WeatherForecast("London", "London", DateTimeOffset.UtcNow, 0, days);
        var handler = new Handler();
        var result = await new WeatherService(new HttpClient(handler), Settings(JsonSerializer.Serialize(cached)).Object)
            .GetForecastAsync("London");
        Assert.Equal(cached.FetchedAt, result!.FetchedAt);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetForecast_DifferentCity_DoesNotLeakCachedCity()
    {
        var stale = new WeatherForecast("London", "London", DateTimeOffset.UtcNow, 0, Array.Empty<WeatherDay>());
        Assert.Null(await new WeatherService(new HttpClient(new Handler()), Settings(JsonSerializer.Serialize(stale)).Object)
            .GetForecastAsync("Paris"));
    }

    [Fact]
    public async Task GetForecast_CorruptCache_FetchesNewForecast()
    {
        Assert.NotNull(await new WeatherService(new HttpClient(new Handler(Geo, Forecast())), Settings("{broken").Object)
            .GetForecastAsync("London"));
    }

    [Fact]
    public async Task GetForecast_Cancelled_PropagatesCancellation()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new WeatherService(new HttpClient(new Handler()), Settings().Object)
                .GetForecastAsync("London", new CancellationToken(true)));
    }

    [Theory]
    [InlineData(0, WeatherCondition.Clear)]
    [InlineData(1, WeatherCondition.PartlyCloudy)]
    [InlineData(2, WeatherCondition.PartlyCloudy)]
    [InlineData(3, WeatherCondition.Cloudy)]
    [InlineData(45, WeatherCondition.Fog)]
    [InlineData(48, WeatherCondition.Fog)]
    [InlineData(51, WeatherCondition.Drizzle)]
    [InlineData(53, WeatherCondition.Drizzle)]
    [InlineData(55, WeatherCondition.Drizzle)]
    [InlineData(56, WeatherCondition.Drizzle)]
    [InlineData(57, WeatherCondition.Drizzle)]
    [InlineData(61, WeatherCondition.Rain)]
    [InlineData(63, WeatherCondition.Rain)]
    [InlineData(65, WeatherCondition.Rain)]
    [InlineData(66, WeatherCondition.Rain)]
    [InlineData(67, WeatherCondition.Rain)]
    [InlineData(80, WeatherCondition.Rain)]
    [InlineData(81, WeatherCondition.Rain)]
    [InlineData(82, WeatherCondition.Rain)]
    [InlineData(71, WeatherCondition.Snow)]
    [InlineData(73, WeatherCondition.Snow)]
    [InlineData(75, WeatherCondition.Snow)]
    [InlineData(77, WeatherCondition.Snow)]
    [InlineData(85, WeatherCondition.Snow)]
    [InlineData(86, WeatherCondition.Snow)]
    [InlineData(95, WeatherCondition.Thunder)]
    [InlineData(96, WeatherCondition.Thunder)]
    [InlineData(99, WeatherCondition.Thunder)]
    [InlineData(-1, WeatherCondition.Unknown)]
    public void GetCondition_WmoCode_MapsCondition(int code, WeatherCondition expected)
        => Assert.Equal(expected, WeatherService.GetCondition(code));

    [Theory]
    [InlineData(0, "F", 32)]
    [InlineData(100, "F", 212)]
    [InlineData(-40, "F", -40)]
    [InlineData(12.5, "C", 12.5)]
    public void ConvertTemperature_Unit_Converts(double value, string unit, double expected)
        => Assert.Equal(expected, WeatherService.ConvertTemperature(value, unit), 6);

    [Theory]
    [InlineData("en-US", "F")]
    [InlineData("en-GB", "C")]
    [InlineData("", "C")]
    public void DefaultUnit_Region_UsesRegionalDefault(string culture, string expected)
        => Assert.Equal(expected, WeatherService.DefaultUnit(CultureInfo.GetCultureInfo(culture)));
}
