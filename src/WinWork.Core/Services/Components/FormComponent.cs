using System.Text.Json;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Services.Components;

public class FormComponent : IAppComponent
{
    private readonly IModalService _modalService;

    public FormComponent(IModalService modalService)
    {
        _modalService = modalService;
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<FormConfig>(configuration) ?? new FormConfig();
        var outputs = new Dictionary<string, object>();

        try
        {
            // Build form prompt with all fields
            var formPrompt = string.IsNullOrEmpty(config.Title) ? "Please fill the form:" : config.Title;
            formPrompt += "\n\n";

            var fieldValues = new Dictionary<string, string>();

            // For now, use simple message box prompts for each field
            // In a real implementation, you'd create a custom WPF dialog with proper form controls
            foreach (var field in config.Fields ?? new List<FormField>())
            {
                var fieldPrompt = $"{field.Label}";
                if (field.Required)
                    fieldPrompt += " (required)";
                if (!string.IsNullOrEmpty(field.DefaultValue))
                    fieldPrompt += $"\nDefault: {field.DefaultValue}";

                // Use modal service to get input
                var result = _modalService.ShowInputDialog(fieldPrompt, field.Label);
                
                if (string.IsNullOrEmpty(result) && field.Required)
                {
                    outputs["Success"] = false;
                    outputs["Error"] = $"Required field '{field.Label}' was not provided";
                    return outputs;
                }

                fieldValues[field.Name] = result ?? field.DefaultValue ?? "";
                outputs[field.Name] = fieldValues[field.Name];
            }

            outputs["Success"] = true;
            outputs["FormData"] = JsonSerializer.Serialize(fieldValues);
        }
        catch (Exception ex)
        {
            outputs["Success"] = false;
            outputs["Error"] = ex.Message;
        }

        return outputs;
    }
}

public class FormConfig
{
    public string Title { get; set; } = "Form Input";
    public List<FormField>? Fields { get; set; }
}

public class FormField
{
    public string Name { get; set; } = "";
    public string Label { get; set; } = "";
    public string Type { get; set; } = "text"; // text, number, checkbox, dropdown
    public bool Required { get; set; } = false;
    public string? DefaultValue { get; set; }
    public List<string>? Options { get; set; } // For dropdown
}
