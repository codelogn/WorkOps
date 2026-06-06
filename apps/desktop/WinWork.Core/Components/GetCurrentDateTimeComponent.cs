using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that gets the current date and time with optional formatting
/// </summary>
public class GetCurrentDateTimeComponent : IAppComponent
{
    private readonly ILogger<GetCurrentDateTimeComponent>? _logger;

    public GetCurrentDateTimeComponent(ILogger<GetCurrentDateTimeComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<GetCurrentDateTimeConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var now = config.UseUtc == true ? DateTime.UtcNow : DateTime.Now;
        var format = config.Format ?? "yyyy-MM-dd HH:mm:ss";

        string formatted;
        try
        {
            formatted = now.ToString(format, CultureInfo.InvariantCulture);
        }
        catch
        {
            formatted = now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        _logger?.LogDebug("GetCurrentDateTimeComponent: {DateTime} formatted as '{Formatted}'", now, formatted);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["dateTime"] = now,
            ["formatted"] = formatted,
            ["date"] = now.Date,
            ["time"] = now.TimeOfDay,
            ["year"] = now.Year,
            ["month"] = now.Month,
            ["day"] = now.Day,
            ["hour"] = now.Hour,
            ["minute"] = now.Minute,
            ["second"] = now.Second,
            ["timestamp"] = new DateTimeOffset(now).ToUnixTimeSeconds()
        });
    }

    private class GetCurrentDateTimeConfig
    {
        public string? Format { get; set; }
        public bool? UseUtc { get; set; }
    }
}
