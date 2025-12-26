using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Add a duration to a date/time.
/// </summary>
public class AddDurationComponent : IAppComponent
{
    private class Config
    {
        public double Amount { get; set; } = 1;
        public string Unit { get; set; } = "minutes";
        public bool AssumeUtc { get; set; } = true;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var input = inputs.TryGetValue("value", out var value) ? value?.ToString() : null;
        var date = ParseDate(input, config.AssumeUtc);

        date = Apply(date, config.Amount, config.Unit);
        var offset = new DateTimeOffset(date);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = date.ToString("o", CultureInfo.InvariantCulture),
            ["timestamp"] = offset.ToUnixTimeSeconds()
        });
    }

    private static DateTime ParseDate(string? input, bool assumeUtc)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return assumeUtc ? DateTime.UtcNow : DateTime.Now;
        }

        if (DateTime.TryParse(input, CultureInfo.InvariantCulture, assumeUtc ? DateTimeStyles.AssumeUniversal : DateTimeStyles.None, out var parsed))
        {
            return assumeUtc ? parsed.ToUniversalTime() : parsed;
        }

        return assumeUtc ? DateTime.UtcNow : DateTime.Now;
    }

    private static DateTime Apply(DateTime value, double amount, string unit)
    {
        return unit.ToLowerInvariant() switch
        {
            "seconds" => value.AddSeconds(amount),
            "minutes" => value.AddMinutes(amount),
            "hours" => value.AddHours(amount),
            "days" => value.AddDays(amount),
            _ => value
        };
    }
}
