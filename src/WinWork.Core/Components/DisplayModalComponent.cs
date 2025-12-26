using System;
using System.Collections.Generic;
using System.Linq;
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

        // Priority: 1. Direct input ports (title_var, message_var), 2. Template replacement {{var}}, 3. Static config
        string title = config.Title ?? "Message";
        string message = config.Message ?? "";

        // Check for direct input values (title_var, message_var inputs take priority)
        if (inputs.TryGetValue("title_var", out var titleInput) && titleInput != null)
        {
            title = titleInput.ToString() ?? title;
            _logger.LogDebug("Using title from title_var input: {Title}", title);
        }
        
        if (inputs.TryGetValue("message_var", out var messageInput) && messageInput != null)
        {
            message = messageInput.ToString() ?? message;
            _logger.LogDebug("Using message from message_var input: {Message}", message);
        }

        // Replace {{variable}} patterns with input values
        message = ReplaceVariables(message, inputs);
        title = ReplaceVariables(title, inputs);

        // If showData is true, append formatted input data to message
        if (config.ShowData && inputs.Any())
        {
            var dataText = "\n\n" + string.Join("\n", inputs.Select(kvp => 
            {
                // Skip the special input variables we already handled
                if (kvp.Key == "title_var" || kvp.Key == "message_var")
                    return null;
                    
                var value = kvp.Value;
                // Format JSON objects nicely
                if (value is JsonElement jsonElement)
                {
                    return $"{kvp.Key}: {JsonSerializer.Serialize(jsonElement, new JsonSerializerOptions { WriteIndented = true })}";
                }
                return $"{kvp.Key}: {value}";
            }).Where(s => s != null));
            message += dataText;
        }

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
        
        [JsonPropertyName("showData")]
        public bool ShowData { get; set; } = false;
    }
}
