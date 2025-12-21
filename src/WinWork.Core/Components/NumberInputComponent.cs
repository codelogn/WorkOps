using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that prompts user for a number input
/// </summary>
public class NumberInputComponent : IAppComponent
{
    private readonly IModalService _modalService;
    private readonly ILogger<NumberInputComponent>? _logger;

    public NumberInputComponent(IModalService modalService, ILogger<NumberInputComponent>? logger = null)
    {
        _modalService = modalService ?? throw new ArgumentNullException(nameof(modalService));
        _logger = logger;
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<NumberInputConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        _logger?.LogDebug("NumberInputComponent: Showing number input dialog with prompt '{Prompt}'", config.Prompt);

        // Show input dialog
        var result = await _modalService.ShowInputAsync(
            config.Prompt ?? "Enter number:",
            config.DefaultValue?.ToString() ?? "",
            "Enter a number");

        double number = config.DefaultValue ?? 0;
        bool submitted = false;

        if (result != null && double.TryParse(result, out var parsed))
        {
            // Apply min/max constraints
            if (config.Min.HasValue && parsed < config.Min.Value)
                parsed = config.Min.Value;
            if (config.Max.HasValue && parsed > config.Max.Value)
                parsed = config.Max.Value;
            
            number = parsed;
            submitted = true;
        }

        _logger?.LogDebug("NumberInputComponent: Result = {Number}, Submitted = {Submitted}", number, submitted);

        return new Dictionary<string, object>
        {
            ["number"] = number,
            ["submitted"] = submitted
        };
    }

    private class NumberInputConfig
    {
        public string? Prompt { get; set; } = "Enter number:";
        public double? DefaultValue { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
    }
}
