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
/// Component that joins array elements into a single string
/// </summary>
public class ArrayJoinComponent : IAppComponent
{
    private readonly ILogger<ArrayJoinComponent>? _logger;

    public ArrayJoinComponent(ILogger<ArrayJoinComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<ArrayJoinConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var inputArray = new List<string>();
        
        if (inputs.ContainsKey("array") && inputs["array"] is IEnumerable<object> enumerable)
        {
            inputArray = enumerable.Select(item => item?.ToString() ?? "").ToList();
        }

        var separator = config.Separator ?? ", ";
        var result = string.Join(separator, inputArray);

        _logger?.LogDebug("ArrayJoinComponent: Joined {Count} items with separator '{Separator}'", 
            inputArray.Count, separator);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = result,
            ["length"] = result.Length,
            ["itemCount"] = inputArray.Count
        });
    }

    private class ArrayJoinConfig
    {
        public string? Separator { get; set; }
    }
}
