using WinWork.Models;

namespace WinWork.Core.Tests.Models;

/// <summary>
/// Tests for WhiteboardConfig JSON serialization round-trips and factory methods.
/// These are pure data tests — no external dependencies.
/// </summary>
public class WhiteboardConfigTests
{
    // ── CreateDefault ────────────────────────────────────────────────────────

    [Fact]
    public void CreateDefault_HasEmptySceneAndChecklist()
    {
        var config = WhiteboardConfig.CreateDefault();
        Assert.Equal("{}", config.ExcalidrawData);
        Assert.Empty(config.ChecklistItems);
        Assert.Equal("blank", config.SelectedTemplate);
        Assert.Equal("grid", config.BackgroundPattern);
        Assert.Equal("#f8f9fa", config.BackgroundColor);
    }

    [Fact]
    public void RoundTrip_PreservesBackgroundSettings()
    {
        var original = new WhiteboardConfig
        {
            BackgroundPattern = "dots",
            BackgroundColor = "#fff3bf"
        };

        var restored = WhiteboardConfig.FromJson(original.ToJson());

        Assert.NotNull(restored);
        Assert.Equal("dots", restored!.BackgroundPattern);
        Assert.Equal("#fff3bf", restored.BackgroundColor);
    }

    // ── ToJson / FromJson round-trip ─────────────────────────────────────────

    [Fact]
    public void RoundTrip_PreservesSceneData()
    {
        var original = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[{\"id\":\"r1\",\"type\":\"rectangle\"}]}",
            SelectedTemplate = "kanban"
        };

        var restored = WhiteboardConfig.FromJson(original.ToJson());

        Assert.NotNull(restored);
        Assert.Equal(original.ExcalidrawData, restored!.ExcalidrawData);
        Assert.Equal("kanban", restored.SelectedTemplate);
    }

    [Fact]
    public void RoundTrip_PreservesChecklistItems()
    {
        var original = new WhiteboardConfig();
        original.ChecklistItems.Add(new WhiteboardChecklistItem { Text = "Review design", Done = false });
        original.ChecklistItems.Add(new WhiteboardChecklistItem { Text = "Ship it", Done = true });

        var restored = WhiteboardConfig.FromJson(original.ToJson());

        Assert.NotNull(restored);
        Assert.Equal(2, restored!.ChecklistItems.Count);
        Assert.Equal("Review design", restored.ChecklistItems[0].Text);
        Assert.False(restored.ChecklistItems[0].Done);
        Assert.Equal("Ship it", restored.ChecklistItems[1].Text);
        Assert.True(restored.ChecklistItems[1].Done);
    }

    // ── FromJson edge cases ──────────────────────────────────────────────────

    [Fact]
    public void FromJson_Null_ReturnsNull()
    {
        Assert.Null(WhiteboardConfig.FromJson(null));
    }

    [Fact]
    public void FromJson_Empty_ReturnsNull()
    {
        Assert.Null(WhiteboardConfig.FromJson(""));
        Assert.Null(WhiteboardConfig.FromJson("   "));
    }

    [Fact]
    public void FromJson_MalformedJson_ReturnsNull()
    {
        Assert.Null(WhiteboardConfig.FromJson("{not valid json"));
    }

    [Fact]
    public void FromJson_UnknownFields_IgnoredGracefully()
    {
        var restored = WhiteboardConfig.FromJson("{\"excalidrawData\":\"{}\",\"futureField\":123}");
        Assert.NotNull(restored);
        Assert.Equal("{}", restored!.ExcalidrawData);
    }

    // ── GetSearchText ────────────────────────────────────────────────────────

    [Fact]
    public void GetSearchText_EmptyBoard_ReturnsNull()
    {
        var config = WhiteboardConfig.CreateDefault();
        Assert.Null(config.GetSearchText());
    }

    [Fact]
    public void GetSearchText_ExtractsTextElements()
    {
        var config = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[" +
                "{\"type\":\"text\",\"text\":\"Login Flow\",\"isDeleted\":false}," +
                "{\"type\":\"rectangle\",\"isDeleted\":false}," +
                "{\"type\":\"text\",\"text\":\"Auth Server\",\"isDeleted\":false}]}"
        };
        var result = config.GetSearchText();
        Assert.Equal("Login Flow\nAuth Server", result);
    }

    [Fact]
    public void GetSearchText_SkipsDeletedElements()
    {
        var config = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[" +
                "{\"type\":\"text\",\"text\":\"Visible\",\"isDeleted\":false}," +
                "{\"type\":\"text\",\"text\":\"Removed\",\"isDeleted\":true}]}"
        };
        var result = config.GetSearchText();
        Assert.Equal("Visible", result);
    }

    [Fact]
    public void GetSearchText_SkipsEmptyAndWhitespaceText()
    {
        var config = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[" +
                "{\"type\":\"text\",\"text\":\"  \",\"isDeleted\":false}," +
                "{\"type\":\"text\",\"text\":\"Real content\",\"isDeleted\":false}]}"
        };
        var result = config.GetSearchText();
        Assert.Equal("Real content", result);
    }

    [Fact]
    public void GetSearchText_IncludesChecklistItems()
    {
        var config = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[{\"type\":\"text\",\"text\":\"Board note\",\"isDeleted\":false}]}"
        };
        config.ChecklistItems.Add(new WhiteboardChecklistItem { Text = "Follow up with team", Done = false });
        var result = config.GetSearchText();
        Assert.Equal("Board note\nFollow up with team", result);
    }

    [Fact]
    public void GetSearchText_ChecklistOnly_NoScene_ReturnsChecklistText()
    {
        var config = WhiteboardConfig.CreateDefault();
        config.ChecklistItems.Add(new WhiteboardChecklistItem { Text = "Only item" });
        Assert.Equal("Only item", config.GetSearchText());
    }

    [Fact]
    public void GetSearchText_MalformedSceneJson_StillReturnsChecklist()
    {
        var config = new WhiteboardConfig { ExcalidrawData = "{broken" };
        config.ChecklistItems.Add(new WhiteboardChecklistItem { Text = "Survivor" });
        Assert.Equal("Survivor", config.GetSearchText());
    }

    [Fact]
    public void GetSearchText_DoesNotIncludeShapeMetadata()
    {
        var config = new WhiteboardConfig
        {
            ExcalidrawData = "{\"elements\":[" +
                "{\"type\":\"rectangle\",\"strokeColor\":\"#e03131\",\"backgroundColor\":\"#fff5f5\",\"isDeleted\":false}]}"
        };
        // No text elements → nothing searchable, colors/ids must not leak in
        Assert.Null(config.GetSearchText());
    }
}
