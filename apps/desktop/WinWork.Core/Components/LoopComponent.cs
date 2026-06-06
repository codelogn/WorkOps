using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that loops over an array or a fixed number of times
/// Note: This is a placeholder - actual loop execution requires workflow engine support
/// </summary>
public class LoopComponent : IAppComponent
{
    private readonly ILogger<LoopComponent>? _logger;

    public LoopComponent(ILogger<LoopComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<LoopConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        _logger?.LogDebug("LoopComponent: Mode={Mode}, Count={Count}", config.Mode, config.Count);

        // Get items from inputs if in foreach mode
        object[]? items = null;
        if (config.Mode == "foreach" && inputs.TryGetValue("items", out var inputItems))
        {
            if (inputItems is object[] arr)
            {
                items = arr;
            }
            else if (inputItems is System.Text.Json.JsonElement jsonElement && 
                     jsonElement.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var list = new List<object>();
                foreach (var item in jsonElement.EnumerateArray())
                {
                    list.Add(item);
                }
                items = list.ToArray();
            }
            else if (inputItems is IEnumerable<object> enumerable)
            {
                items = enumerable.ToArray();
            }
        }

        int totalCount = config.Mode == "foreach" 
            ? (items?.Length ?? 0) 
            : config.Count;

        _logger?.LogDebug("LoopComponent: Total iterations = {TotalCount}", totalCount);

        // Note: Actual looping is handled by the workflow engine
        // This component just provides metadata about the loop
        return Task.FromResult(new Dictionary<string, object>
        {
            ["item"] = items?.Length > 0 ? items[0] : new object(),
            ["index"] = 0,
            ["totalCount"] = totalCount,
            ["completed"] = false
        });
    }

    private class LoopConfig
    {
        public string Mode { get; set; } = "foreach";
        public int Count { get; set; } = 10;
    }
}
