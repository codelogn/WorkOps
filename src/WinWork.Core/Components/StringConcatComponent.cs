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
/// Component that concatenates multiple strings together
/// </summary>
public class StringConcatComponent : IAppComponent
{
    private readonly ILogger<StringConcatComponent>? _logger;

    public StringConcatComponent(ILogger<StringConcatComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<StringConcatConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var strings = new List<string>();
        
        // Get strings from inputs
        if (inputs.ContainsKey("string1") && inputs["string1"] != null)
            strings.Add(inputs["string1"].ToString() ?? "");
        if (inputs.ContainsKey("string2") && inputs["string2"] != null)
            strings.Add(inputs["string2"].ToString() ?? "");
        if (inputs.ContainsKey("string3") && inputs["string3"] != null)
            strings.Add(inputs["string3"].ToString() ?? "");

        var separator = config.Separator ?? "";
        var result = string.Join(separator, strings);

        _logger?.LogDebug("StringConcatComponent: Concatenated {Count} strings with separator '{Separator}'", strings.Count, separator);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = result,
            ["length"] = result.Length
        });
    }

    private class StringConcatConfig
    {
        public string? Separator { get; set; }
    }
}
