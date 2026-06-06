using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that delays execution for a specified duration
/// </summary>
public class DelayComponent : IAppComponent
{
    private readonly ILogger<DelayComponent>? _logger;

    public DelayComponent(ILogger<DelayComponent>? logger = null)
    {
        _logger = logger;
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<DelayConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var duration = config.DurationMs ?? 1000;
        var startTime = DateTime.UtcNow;

        _logger?.LogDebug("DelayComponent: Waiting for {Duration}ms", duration);

        await Task.Delay(duration, cancellationToken);

        var endTime = DateTime.UtcNow;
        var actualDuration = (endTime - startTime).TotalMilliseconds;

        _logger?.LogDebug("DelayComponent: Completed after {ActualDuration}ms", actualDuration);

        return new Dictionary<string, object>
        {
            ["completed"] = true,
            ["requestedDuration"] = duration,
            ["actualDuration"] = actualDuration,
            ["timestamp"] = endTime
        };
    }

    private class DelayConfig
    {
        public int? DurationMs { get; set; }
    }
}
