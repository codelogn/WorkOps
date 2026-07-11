using System.Text.Json;
using WinWork.Models;

namespace WinWork.Core.AI;

/// <summary>
/// Maps JSON tool arguments to <see cref="Link"/> entities for all link types.
/// </summary>
public static class LinkToolMapper
{
    private static readonly HashSet<string> LinkScalarFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "url", "type", "command", "terminalType", "cronSchedule", "enableCronSchedule",
        "description", "notes", "parentId", "sortOrder", "iconPath", "isExpanded", "isSelected",
        "isFavorite", "isHotclick", "isWinStartEnabled", "startAt", "previousStartAt",
        "recurrenceKind", "notifyBeforeMinutes", "snoozedUntil", "enableReminder",
        "minutesInterval", "notificationType", "status", "trayMenuPlacement", "menuPlacement",
        "folderOpenTargets",
        "stickyNoteColor", "stickyNoteFontColor", "stickyNoteFontFamily", "stickyNoteFontSize",
        "stickyNotePinned"
    };

    private static readonly HashSet<string> LinkJsonBlobFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "slideshowConfigJson", "eventAutomationConfigJson", "webServiceConfigJson",
        "terminalsConfigJson", "serverConfigJson"
    };

    public static Link CreateFromArgs(JsonElement args)
    {
        var link = new Link
        {
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        ApplyArgs(link, args, isCreate: true);
        return link;
    }

    public static void ApplyArgs(Link link, JsonElement args, bool isCreate = false)
    {
        if (args.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Tool arguments must be a JSON object");

        foreach (var property in args.EnumerateObject())
        {
            var name = property.Name;
            if (name.Equals("id", StringComparison.OrdinalIgnoreCase))
                continue;

            if (name.Equals("type", StringComparison.OrdinalIgnoreCase))
            {
                if (!Enum.TryParse<LinkType>(property.Value.GetString(), true, out var linkType))
                    throw new ArgumentException($"Invalid link type: {property.Value}");
                link.Type = linkType;
                continue;
            }

            if (LinkScalarFields.Contains(name))
            {
                ApplyScalar(link, name, property.Value);
                continue;
            }

            if (LinkJsonBlobFields.Contains(name))
            {
                ApplyJsonBlob(link, name, property.Value);
            }
        }

        if (isCreate && !args.TryGetProperty("type", out _))
            link.Type = LinkType.WebUrl;

        link.UpdatedAt = DateTime.UtcNow;
    }

    public static object ToSummary(Link link)
    {
        return new
        {
            link.Id,
            link.Name,
            link.Url,
            type = link.Type.ToString(),
            link.Command,
            link.TerminalType,
            link.Description,
            link.Notes,
            link.ParentId,
            link.SortOrder,
            link.IsFavorite,
            link.IsHotclick,
            link.Status,
            link.CronSchedule,
            link.EnableCronSchedule,
            link.StartAt,
            link.RecurrenceKind,
            link.NotifyBeforeMinutes,
            link.EnableReminder,
            link.MinutesInterval,
            link.NotificationType,
            link.TrayMenuPlacement,
            link.MenuPlacement,
            link.FolderOpenTargets,
            link.StickyNoteColor,
            link.StickyNoteFontColor,
            link.StickyNoteFontFamily,
            link.StickyNoteFontSize,
            link.StickyNotePinned,
            link.SlideshowConfigJson,
            link.EventAutomationConfigJson,
            link.WebServiceConfigJson,
            link.TerminalsConfigJson,
            link.ServerConfigJson,
            link.CreatedAt,
            link.UpdatedAt
        };
    }

    public static void ValidateJsonBlob(string fieldName, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object && doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new ArgumentException($"{fieldName} must be valid JSON object or array");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"{fieldName} is not valid JSON: {ex.Message}");
        }
    }

    private static void ApplyScalar(Link link, string name, JsonElement value)
    {
        switch (name.ToLowerInvariant())
        {
            case "name": link.Name = value.GetString() ?? string.Empty; break;
            case "url": link.Url = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "command": link.Command = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "terminaltype": link.TerminalType = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "cronschedule": link.CronSchedule = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "enablecronschedule": link.EnableCronSchedule = value.GetBoolean(); break;
            case "description": link.Description = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "notes": link.Notes = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "parentid": link.ParentId = value.ValueKind == JsonValueKind.Null ? null : value.GetInt32(); break;
            case "sortorder": link.SortOrder = value.GetInt32(); break;
            case "iconpath": link.IconPath = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "isexpanded": link.IsExpanded = value.GetBoolean(); break;
            case "isselected": link.IsSelected = value.GetBoolean(); break;
            case "isfavorite": link.IsFavorite = value.GetBoolean(); break;
            case "ishotclick": link.IsHotclick = value.GetBoolean(); break;
            case "iswinstartenabled": link.IsWinStartEnabled = value.GetBoolean(); break;
            case "startat": link.StartAt = ParseDateTime(value); break;
            case "previousstartat": link.PreviousStartAt = ParseDateTime(value); break;
            case "recurrencekind": link.RecurrenceKind = value.GetInt32(); break;
            case "notifybeforeminutes": link.NotifyBeforeMinutes = value.GetInt32(); break;
            case "snoozeduntil": link.SnoozedUntil = ParseDateTime(value); break;
            case "enablereminder": link.EnableReminder = value.GetBoolean(); break;
            case "minutesinterval": link.MinutesInterval = value.GetInt32(); break;
            case "notificationtype": link.NotificationType = value.GetInt32(); break;
            case "status": link.Status = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "traymenuplacement": link.TrayMenuPlacement = value.GetString() ?? string.Empty; break;
            case "menuplacement": link.MenuPlacement = value.GetString() ?? string.Empty; break;
            case "folderopentargets": link.FolderOpenTargets = value.GetString(); break;
            case "stickynotecolor": link.StickyNoteColor = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "stickynotefontcolor": link.StickyNoteFontColor = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "stickynotefontfamily": link.StickyNoteFontFamily = value.ValueKind == JsonValueKind.Null ? null : value.GetString(); break;
            case "stickynotefontsize": link.StickyNoteFontSize = value.ValueKind == JsonValueKind.Null ? null : value.GetDouble(); break;
            case "stickynotepinned": link.StickyNotePinned = value.GetBoolean(); break;
        }
    }

    private static void ApplyJsonBlob(Link link, string name, JsonElement value)
    {
        string? json;
        if (value.ValueKind == JsonValueKind.String)
            json = value.GetString();
        else
            json = value.GetRawText();

        switch (name.ToLowerInvariant())
        {
            case "slideshowconfigjson":
                ValidateJsonBlob(name, json);
                link.SlideshowConfigJson = json;
                break;
            case "eventautomationconfigjson":
                ValidateJsonBlob(name, json);
                link.EventAutomationConfigJson = json;
                break;
            case "webserviceconfigjson":
                ValidateJsonBlob(name, json);
                link.WebServiceConfigJson = json;
                break;
            case "terminalsconfigjson":
                ValidateJsonBlob(name, json);
                link.TerminalsConfigJson = json;
                break;
            case "serverconfigjson":
                ValidateJsonBlob(name, json);
                link.ServerConfigJson = json;
                break;
        }
    }

    private static DateTime? ParseDateTime(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.TryGetDateTime(out var dt))
            return dt;
        if (DateTime.TryParse(value.GetString(), out var parsed))
            return parsed;
        throw new ArgumentException($"Invalid date value: {value}");
    }
}
