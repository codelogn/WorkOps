using System.Text.Json;

namespace WinWork.Core.AI;

public static class WinWorkToolDefinitions
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<ToolDefinition> All => new[]
    {
        Define("list_links", "Get all links from WorkOps", new { type = "object", properties = new { }, additionalProperties = false }),
        Define("list_folders", "List folder links only", new { type = "object", properties = new { }, additionalProperties = false }),
        Define("get_link", "Get a specific link by ID", new { type = "object", properties = new { id = IntProp("Link ID") }, required = new[] { "id" }, additionalProperties = false }),
        Define("search_links", "Search links by query string", new { type = "object", properties = new { query = StrProp("Search query") }, required = new[] { "query" }, additionalProperties = false }),
        Define("create_link", "Create a new link of any supported type", LinkWriteSchema(requiredName: true)),
        Define("update_link", "Update an existing link by ID", LinkWriteSchema(requiredId: true)),
        Define("delete_link", "Delete a link by ID (recursive for folders)", new { type = "object", properties = new { id = IntProp("Link ID") }, required = new[] { "id" }, additionalProperties = false }),
        Define("move_link", "Move a link to a new parent folder and sort order", new
        {
            type = "object",
            properties = new
            {
                linkId = IntProp("Link ID to move"),
                newParentId = new { type = new[] { "integer", "null" }, description = "New parent folder ID, null for root" },
                newSortOrder = IntProp("Sort order within parent")
            },
            required = new[] { "linkId", "newSortOrder" },
            additionalProperties = false
        }),
        Define("toggle_favorite", "Toggle favorite status for a link", new { type = "object", properties = new { id = IntProp("Link ID") }, required = new[] { "id" }, additionalProperties = false }),
        Define("list_tags", "Get all tags", new { type = "object", properties = new { }, additionalProperties = false }),
        Define("get_tags_for_link", "Get tags assigned to a link", new { type = "object", properties = new { linkId = IntProp("Link ID") }, required = new[] { "linkId" }, additionalProperties = false }),
        Define("create_tag", "Create a new tag", new
        {
            type = "object",
            properties = new
            {
                name = StrProp("Tag name"),
                color = StrProp("Hex color, e.g. #3B82F6"),
                description = StrProp("Optional description")
            },
            required = new[] { "name" },
            additionalProperties = false
        }),
        Define("update_tag", "Update an existing tag", new
        {
            type = "object",
            properties = new
            {
                id = IntProp("Tag ID"),
                name = StrProp("Tag name"),
                color = StrProp("Hex color"),
                description = StrProp("Optional description")
            },
            required = new[] { "id" },
            additionalProperties = false
        }),
        Define("delete_tag", "Delete a tag by ID", new { type = "object", properties = new { id = IntProp("Tag ID") }, required = new[] { "id" }, additionalProperties = false }),
        Define("add_tag_to_link", "Assign a tag to a link", new
        {
            type = "object",
            properties = new { linkId = IntProp("Link ID"), tagId = IntProp("Tag ID") },
            required = new[] { "linkId", "tagId" },
            additionalProperties = false
        }),
        Define("remove_tag_from_link", "Remove a tag from a link", new
        {
            type = "object",
            properties = new { linkId = IntProp("Link ID"), tagId = IntProp("Tag ID") },
            required = new[] { "linkId", "tagId" },
            additionalProperties = false
        }),
        Define("export_data", "Export all links to a temporary CSV file", new { type = "object", properties = new { }, additionalProperties = false })
    };

    private static ToolDefinition Define(string name, string description, object schema)
    {
        var json = JsonSerializer.SerializeToElement(schema, JsonOptions);
        return new ToolDefinition { Name = name, Description = description, ParametersSchema = json };
    }

    private static object StrProp(string description) => new { type = "string", description };
    private static object IntProp(string description) => new { type = "integer", description };

    private static object LinkWriteSchema(bool requiredName = false, bool requiredId = false)
    {
        var required = new List<string>();
        if (requiredName) required.Add("name");
        if (requiredId) required.Add("id");

        return new
        {
            type = "object",
            properties = new
            {
                id = IntProp("Link ID (update only)"),
                name = StrProp("Display name"),
                type = StrProp("LinkType enum: Folder, WebUrl, FilePath, Application, FolderPath, WindowsStoreApp, SystemLocation, Notes, Terminal, Time, ToDo, WebView, Slideshow, StickyNote, EventAutomation, WebService, Terminals, Server"),
                url = StrProp("URL, file path, or application path"),
                command = StrProp("Terminal command(s)"),
                terminalType = StrProp("Terminal shell profile"),
                cronSchedule = StrProp("Cron expression for Terminal"),
                enableCronSchedule = new { type = "boolean", description = "Enable cron for Terminal" },
                description = StrProp("Description"),
                notes = StrProp("Notes content"),
                parentId = new { type = new[] { "integer", "null" }, description = "Parent folder ID" },
                sortOrder = IntProp("Sort order"),
                status = StrProp("ToDo/Time status"),
                startAt = StrProp("ISO datetime for Time items"),
                recurrenceKind = IntProp("0=None,1=Hourly,2=Daily,3=Weekly,4=Monthly,5=Yearly"),
                notifyBeforeMinutes = IntProp("Minutes before Time reminder"),
                enableReminder = new { type = "boolean" },
                minutesInterval = IntProp("Reminder interval minutes"),
                notificationType = IntProp("0=Balloon,1=Toast,2=Custom,3=TTS"),
                stickyNoteColor = StrProp("Sticky note background hex color"),
                stickyNoteFontColor = StrProp("Sticky note font color"),
                stickyNoteFontFamily = StrProp("Sticky note font family"),
                stickyNoteFontSize = new { type = "number", description = "Sticky note font size" },
                stickyNotePinned = new { type = "boolean" },
                slideshowConfigJson = StrProp("JSON config for Slideshow"),
                eventAutomationConfigJson = StrProp("JSON config for EventAutomation"),
                webServiceConfigJson = StrProp("JSON config for WebService"),
                terminalsConfigJson = StrProp("JSON config for Terminals workspace"),
                serverConfigJson = StrProp("JSON config for Server connection"),
                isFavorite = new { type = "boolean" },
                isHotclick = new { type = "boolean" },
                menuPlacement = StrProp("Comma-separated placements e.g. Dock"),
                trayMenuPlacement = StrProp("Tray menu placement")
            },
            required = required.ToArray(),
            additionalProperties = false
        };
    }
}
