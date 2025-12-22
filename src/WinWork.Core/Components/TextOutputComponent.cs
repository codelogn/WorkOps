using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that displays formatted text output
/// </summary>
public class TextOutputComponent : IAppComponent
{
    private readonly IModalService _modalService;
    private readonly ILogger<TextOutputComponent>? _logger;

    public TextOutputComponent(IModalService modalService, ILogger<TextOutputComponent>? logger = null)
    {
        _modalService = modalService ?? throw new ArgumentNullException(nameof(modalService));
        _logger = logger;
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<TextOutputConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get the data to display
        object? data = null;
        if (inputs.TryGetValue("data", out var inputData))
        {
            data = inputData;
        }

        // Format the output based on configuration
        string formattedText = FormatOutput(data, config.Format ?? "plain");

        _logger?.LogDebug("TextOutputComponent: Displaying text output, format={Format}, length={Length}", 
            config.Format, formattedText.Length);

        // Show the formatted output in a modal
        await _modalService.ShowModalAsync(
            config.Title ?? "Output",
            formattedText);

        return new Dictionary<string, object>
        {
            ["displayed"] = true
        };
    }

    private string FormatOutput(object? data, string format)
    {
        if (data == null)
            return "(null)";

        switch (format.ToLower())
        {
            case "json":
                try
                {
                    if (data is string str)
                    {
                        // Try to parse and re-format as JSON
                        var obj = JsonSerializer.Deserialize<object>(str);
                        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
                    }
                    return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                }
                catch
                {
                    return data.ToString() ?? "";
                }

            case "markdown":
            case "html":
                // For now, just return as-is (could be enhanced with actual rendering)
                return data.ToString() ?? "";

            case "plain":
            default:
                return data.ToString() ?? "";
        }
    }

    private class TextOutputConfig
    {
        public string? Title { get; set; } = "Output";
        public string? Format { get; set; } = "plain";
    }
}
