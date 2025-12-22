using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that composes/transforms data using a template
/// </summary>
public class ComposeComponent : IAppComponent
{
    private readonly ILogger<ComposeComponent>? _logger;

    public ComposeComponent(ILogger<ComposeComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<ComposeConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var template = config.Template ?? "";
        var result = template;

        // Simple token replacement: {{inputName}}
        foreach (var input in inputs)
        {
            var token = $"{{{{{input.Key}}}}}";
            var value = input.Value?.ToString() ?? "";
            result = result.Replace(token, value);
        }

        _logger?.LogDebug("ComposeComponent: Composed output from {InputCount} inputs", inputs.Count);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["output"] = result,
            ["length"] = result.Length
        });
    }

    private class ComposeConfig
    {
        public string? Template { get; set; }
    }
}
