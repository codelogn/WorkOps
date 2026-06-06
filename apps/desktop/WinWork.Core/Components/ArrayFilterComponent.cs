using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that filters an array based on a condition
/// </summary>
public class ArrayFilterComponent : IAppComponent
{
    private readonly ILogger<ArrayFilterComponent>? _logger;

    public ArrayFilterComponent(ILogger<ArrayFilterComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<ArrayFilterConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var inputArray = new List<object>();
        
        if (inputs.ContainsKey("array") && inputs["array"] is IEnumerable<object> enumerable)
        {
            inputArray = enumerable.ToList();
        }

        // Simple filter: keep non-empty items
        var filtered = inputArray.Where(item => 
            item != null && !string.IsNullOrWhiteSpace(item.ToString())
        ).ToList();

        _logger?.LogDebug("ArrayFilterComponent: Filtered array from {OriginalCount} to {FilteredCount} items", 
            inputArray.Count, filtered.Count);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["filtered"] = filtered,
            ["count"] = filtered.Count,
            ["originalCount"] = inputArray.Count
        });
    }

    private class ArrayFilterConfig
    {
        public string? FilterType { get; set; }
    }
}
