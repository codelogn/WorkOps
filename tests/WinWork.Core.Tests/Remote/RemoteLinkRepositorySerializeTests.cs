using System.Text.Json;
using WinWork.Core.Remote;
using WinWork.Models;

namespace WinWork.Core.Tests.Remote;

/// <summary>
/// Round-trip tests for RemoteLinkRepository serialize/deserialize so RemoteOnly
/// mode preserves newer link fields (whiteboard, spreadsheet, folder open-with, etc.).
/// </summary>
public class RemoteLinkRepositorySerializeTests
{
    private static Link RoundTrip(Link source)
    {
        var dict = RemoteLinkRepository.LinkToDict(source);
        // Simulate API response shape: include id and merge dict values
        dict["id"] = source.Id;
        var json = JsonSerializer.Serialize(dict);
        using var doc = JsonDocument.Parse(json);
        return RemoteLinkRepository.DeserializeLink(doc.RootElement);
    }

    [Fact]
    public void RoundTrip_PreservesFolderOpenTargetsAndStickyPin()
    {
        var source = new Link
        {
            Id = 42,
            Name = "Docs",
            Type = LinkType.FolderPath,
            Url = @"C:\docs",
            FolderOpenTargets = "Explorer,PowerShell,CMD",
            StickyNotePinned = true,
            StickyNoteColor = "#FFFACD",
            StickyNoteFontColor = "#333311",
            StickyNoteFontFamily = "Segoe UI",
            StickyNoteFontSize = 16,
        };

        var result = RoundTrip(source);

        Assert.Equal(source.FolderOpenTargets, result.FolderOpenTargets);
        Assert.True(result.StickyNotePinned);
        Assert.Equal(source.StickyNoteColor, result.StickyNoteColor);
        Assert.Equal(source.StickyNoteFontColor, result.StickyNoteFontColor);
        Assert.Equal(source.StickyNoteFontFamily, result.StickyNoteFontFamily);
        Assert.Equal(source.StickyNoteFontSize, result.StickyNoteFontSize);
    }

    [Fact]
    public void RoundTrip_PreservesWhiteboardAndSpreadsheetFields()
    {
        var wb = """{"excalidrawData":"{}","checklistItems":[{"text":"A","done":false}],"selectedTemplate":"kanban","backgroundPattern":"grid","backgroundColor":"#f8f9fa"}""";
        var ss = """{"sheets":[{"name":"Sheet1","cells":{}}]}""";
        var source = new Link
        {
            Id = 7,
            Name = "Board",
            Type = LinkType.Whiteboard,
            WhiteboardConfigJson = wb,
            WhiteboardSearchText = "A",
            SpreadsheetConfigJson = ss,
            SpreadsheetSearchText = "cell text",
            ServerConfigJson = """{"host":"10.0.0.1","port":22}""",
        };

        var result = RoundTrip(source);

        Assert.Equal(source.WhiteboardConfigJson, result.WhiteboardConfigJson);
        Assert.Equal(source.WhiteboardSearchText, result.WhiteboardSearchText);
        Assert.Equal(source.SpreadsheetConfigJson, result.SpreadsheetConfigJson);
        Assert.Equal(source.SpreadsheetSearchText, result.SpreadsheetSearchText);
        Assert.Equal(source.ServerConfigJson, result.ServerConfigJson);
    }

    [Fact]
    public void RoundTrip_PreservesNotesAndNotesSearchText()
    {
        var source = new Link
        {
            Id = 11,
            Name = "Meeting notes",
            Type = LinkType.Notes,
            Notes = "**Bold** plan",
            NotesSearchText = "Bold plan",
        };

        var result = RoundTrip(source);

        Assert.Equal(source.Notes, result.Notes);
        Assert.Equal(source.NotesSearchText, result.NotesSearchText);
    }

    [Fact]
    public void RoundTrip_PreservesRecurrenceAndServiceConfigs()
    {
        var source = new Link
        {
            Id = 9,
            Name = "Task",
            Type = LinkType.ToDo,
            RecurrenceRuleJson = """{"v":1,"freq":"weekly","interval":1}""",
            RecurrenceKind = 3,
            WebServiceConfigJson = """{"method":"GET","url":"https://example.com"}""",
            TerminalsConfigJson = """{"profiles":[{"name":"PS","mode":"Local"}]}""",
            EventAutomationConfigJson = """{"sources":[]}""",
            SlideshowConfigJson = """{"layout":0,"panels":[]}""",
        };

        var result = RoundTrip(source);

        Assert.Equal(source.RecurrenceRuleJson, result.RecurrenceRuleJson);
        Assert.Equal(source.RecurrenceKind, result.RecurrenceKind);
        Assert.Equal(source.WebServiceConfigJson, result.WebServiceConfigJson);
        Assert.Equal(source.TerminalsConfigJson, result.TerminalsConfigJson);
        Assert.Equal(source.EventAutomationConfigJson, result.EventAutomationConfigJson);
        Assert.Equal(source.SlideshowConfigJson, result.SlideshowConfigJson);
    }

    [Fact]
    public void LinkToDict_IncludesParityKeys()
    {
        var link = new Link
        {
            Name = "x",
            FolderOpenTargets = "Explorer",
            StickyNotePinned = true,
            ServerConfigJson = "{}",
            WhiteboardConfigJson = "{}",
            WhiteboardSearchText = "t",
            SpreadsheetConfigJson = "{}",
            SpreadsheetSearchText = "s",
            NotesSearchText = "n",
            RecurrenceRuleJson = "{}",
            WebServiceConfigJson = "{}",
            TerminalsConfigJson = "{}",
        };

        var dict = RemoteLinkRepository.LinkToDict(link);

        Assert.Equal("Explorer", dict["folder_open_targets"]);
        Assert.Equal(true, dict["sticky_note_pinned"]);
        Assert.Equal("{}", dict["server_config_json"]);
        Assert.Equal("{}", dict["whiteboard_config_json"]);
        Assert.Equal("t", dict["whiteboard_search_text"]);
        Assert.Equal("{}", dict["spreadsheet_config_json"]);
        Assert.Equal("s", dict["spreadsheet_search_text"]);
        Assert.Equal("n", dict["notes_search_text"]);
        Assert.Equal("{}", dict["recurrence_rule_json"]);
        Assert.Equal("{}", dict["web_service_config_json"]);
        Assert.Equal("{}", dict["terminals_config_json"]);
    }
}
