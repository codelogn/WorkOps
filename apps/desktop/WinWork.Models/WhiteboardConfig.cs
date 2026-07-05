using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

/// <summary>
/// A single action-item checklist entry stored on the whiteboard.
/// </summary>
public class WhiteboardChecklistItem
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("done")]
    public bool Done { get; set; }
}

/// <summary>
/// Full whiteboard configuration stored as JSON on the Link entity.
/// Contains the Excalidraw scene and the optional action-items checklist.
/// </summary>
public class WhiteboardConfig
{
    private static readonly JsonSerializerOptions _opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Serialized Excalidraw scene (elements + appState + files) as a JSON object string.
    /// </summary>
    [JsonPropertyName("excalidrawData")]
    public string ExcalidrawData { get; set; } = "{}";

    /// <summary>
    /// Action-items checklist displayed as a floating widget on the canvas.
    /// </summary>
    [JsonPropertyName("checklistItems")]
    public List<WhiteboardChecklistItem> ChecklistItems { get; set; } = new();

    /// <summary>
    /// Template key used the first time a new board is opened (e.g. "blank", "kanban").
    /// After the first save this is ignored.
    /// </summary>
    [JsonPropertyName("selectedTemplate")]
    public string SelectedTemplate { get; set; } = "blank";

    /// <summary>
    /// Canvas background pattern: grid, dots, none, transparent.
    /// Stored separately from Excalidraw scene JSON for faster load/save.
    /// </summary>
    [JsonPropertyName("backgroundPattern")]
    public string BackgroundPattern { get; set; } = "grid";

    /// <summary>
    /// Canvas background color (hex). Ignored when pattern is transparent.
    /// </summary>
    [JsonPropertyName("backgroundColor")]
    public string BackgroundColor { get; set; } = "#f8f9fa";

    public string ToJson() => JsonSerializer.Serialize(this, _opts);

    public static WhiteboardConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<WhiteboardConfig>(json, _opts);
        }
        catch
        {
            return null;
        }
    }

    public static WhiteboardConfig CreateDefault() => new();

    /// <summary>
    /// Extract all human-readable text from the board — text-element content plus
    /// checklist items — into one newline-separated string for the search index.
    /// Skips images, shapes without text, and all other scene noise (ids, colors, base64).
    /// Returns null when the board contains no text at all.
    /// </summary>
    public string? GetSearchText()
    {
        var parts = new List<string>();

        try
        {
            using var doc = JsonDocument.Parse(ExcalidrawData);
            if (doc.RootElement.TryGetProperty("elements", out var elements) &&
                elements.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in elements.EnumerateArray())
                {
                    // Deleted elements stay in the scene JSON but shouldn't be searchable
                    if (el.TryGetProperty("isDeleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
                        continue;

                    if (el.TryGetProperty("text", out var text) &&
                        text.ValueKind == JsonValueKind.String)
                    {
                        var value = text.GetString();
                        if (!string.IsNullOrWhiteSpace(value))
                            parts.Add(value.Trim());
                    }
                }
            }
        }
        catch
        {
            // Malformed scene JSON — fall through with whatever we have
        }

        foreach (var item in ChecklistItems)
        {
            if (!string.IsNullOrWhiteSpace(item.Text))
                parts.Add(item.Text.Trim());
        }

        return parts.Count > 0 ? string.Join("\n", parts) : null;
    }
}
