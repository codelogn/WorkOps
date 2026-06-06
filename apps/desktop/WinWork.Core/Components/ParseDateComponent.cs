using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Parse a date/time string into parts.
/// </summary>
public class ParseDateComponent : IAppComponent
{
    private class Config
    {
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
        var offset = new DateTimeOffset(date);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["year"] = date.Year,
            ["month"] = date.Month,
            ["day"] = date.Day,
            ["time"] = date.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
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
}
