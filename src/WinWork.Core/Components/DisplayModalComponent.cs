using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that displays a modal dialog with a message
/// </summary>
public class DisplayModalComponent : IAppComponent
{
    private readonly IModalService _modalService;
    private readonly ILogger<DisplayModalComponent> _logger;

    public DisplayModalComponent(IModalService modalService, ILogger<DisplayModalComponent> logger)
    {
        _modalService = modalService ?? throw new ArgumentNullException(nameof(modalService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("DisplayModalComponent.ExecuteAsync: Configuration={Configuration}", configuration);
        _logger.LogDebug("DisplayModalComponent.ExecuteAsync: Inputs={Inputs}", string.Join(", ", inputs.Keys));

        var config = JsonSerializer.Deserialize<DisplayModalConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        _logger.LogDebug("DisplayModalComponent.ExecuteAsync: Deserialized config - Title='{Title}', Message='{Message}', Type='{Type}'", 
            config.Title ?? "(null)", config.Message ?? "(null)", config.Type ?? "(null)");

        // Replace variables in message
        var message = ReplaceVariables(config.Message, inputs);
        var title = ReplaceVariables(config.Title, inputs);

        _logger.LogInformation("DisplayModalComponent: Showing dialog - Title='{Title}', Message='{Message}', Type='{Type}', Buttons='{Buttons}'", 
            title, message, config.Type, config.Buttons);

        // Parse button type
        var buttons = config.Buttons?.ToLowerInvariant() switch
        {
            "okcancel" or "ok_cancel" => ModalButtons.OkCancel,
            "yesno" or "yes_no" => ModalButtons.YesNo,
            "yesnocancel" or "yes_no_cancel" => ModalButtons.YesNoCancel,
            _ => ModalButtons.Ok
        };

        // Parse icon type
        var icon = config.Type?.ToLowerInvariant() switch
        {
            "warning" or "warn" => ModalIcon.Warning,
            "error" or "danger" => ModalIcon.Error,
            "question" or "confirm" => ModalIcon.Question,
            "success" => ModalIcon.Information,
            _ => ModalIcon.Information
        };

        // Show the modal with proper buttons and icon
        ModalResult result;
        if (buttons == ModalButtons.Ok)
        {
            await _modalService.ShowModalAsync(title, message);
            result = ModalResult.Ok;
        }
        else
        {
            result = await _modalService.ShowModalAsync(title, message, buttons, icon);
        }

        // Build rich output
        var outputs = new Dictionary<string, object>
        {
            ["clicked"] = true,
            ["result"] = result.ToString().ToLowerInvariant(),
            ["confirmed"] = result == ModalResult.Ok || result == ModalResult.Yes,
            ["cancelled"] = result == ModalResult.Cancel || result == ModalResult.No,
            ["title"] = title,
            ["message"] = message,
            ["buttonClicked"] = result switch
            {
                ModalResult.Ok => "ok",
                ModalResult.Cancel => "cancel",
                ModalResult.Yes => "yes",
                ModalResult.No => "no",
                _ => "none"
            }
        };

        _logger.LogInformation("DisplayModalComponent: Dialog closed with result={Result}", result);

        return outputs;
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        foreach (var (key, value) in variables)
        {
            text = text.Replace($"{{{{{key}}}}}", value?.ToString() ?? "");
        }
        return text;
    }

    private class DisplayModalConfig
    {
        [JsonPropertyName("title")]
        public string Title { get; set; } = "Message";
        
        [JsonPropertyName("message")]
        public string Message { get; set; } = "";
        
        [JsonPropertyName("type")]
        public string? Type { get; set; } = "info";
        
        [JsonPropertyName("buttons")]
        public string? Buttons { get; set; } = "ok";
    }
}
