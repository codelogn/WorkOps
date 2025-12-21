using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that delays execution for a specified duration
/// </summary>
public class WaitComponent : IAppComponent
{
    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<WaitConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var delay = TimeSpan.FromSeconds(config.Seconds);
        await Task.Delay(delay, cancellationToken);

        var outputs = new Dictionary<string, object>
        {
            ["waited"] = true,
            ["duration"] = config.Seconds
        };

        return outputs;
    }

    private class WaitConfig
    {
        public int Seconds { get; set; } = 1;
    }
}
