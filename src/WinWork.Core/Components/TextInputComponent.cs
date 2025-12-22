using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that prompts user for text input
/// </summary>
public class TextInputComponent : IAppComponent
{
    private readonly IModalService _modalService;
    private readonly ILogger<TextInputComponent>? _logger;

    public TextInputComponent(IModalService modalService, ILogger<TextInputComponent>? logger = null)
    {
        _modalService = modalService ?? throw new ArgumentNullException(nameof(modalService));
        _logger = logger;
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<TextInputConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        _logger?.LogDebug("TextInputComponent: Showing input dialog with prompt '{Prompt}'", config.Prompt);

        // Show input dialog
        var result = await _modalService.ShowInputAsync(
            config.Prompt ?? "Enter text:",
            config.DefaultValue ?? "",
            config.Placeholder ?? "");

        _logger?.LogDebug("TextInputComponent: User input received, submitted={Submitted}", result != null);

        return new Dictionary<string, object>
        {
            ["text"] = result ?? config.DefaultValue ?? string.Empty,
            ["submitted"] = result != null
        };
    }

    private class TextInputConfig
    {
        public string? Prompt { get; set; } = "Enter text:";
        public string? Placeholder { get; set; }
        public string? DefaultValue { get; set; }
    }
}
