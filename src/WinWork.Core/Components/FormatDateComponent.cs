using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Format a date/time string.
/// </summary>
public class FormatDateComponent : IAppComponent
{
    private class Config
    {
        public string? Format { get; set; }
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

        var formatted = date.ToString(config.Format ?? "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var timestamp = new DateTimeOffset(date).ToUnixTimeSeconds();

        return Task.FromResult(new Dictionary<string, object>
        {
            ["formatted"] = formatted,
            ["timestamp"] = timestamp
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
