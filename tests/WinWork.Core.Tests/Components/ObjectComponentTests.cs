using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// Object/dot-notation components: MergeObjectsComponent, GetPropComponent, SetPropComponent.
/// Config keys are PascalCase (System.Text.Json is case-sensitive by default).
/// </summary>
public class ObjectComponentTests
{
    // ── MergeObjectsComponent ─────────────────────────────────────────────────
    // Inputs: "primary", "secondary" (IDictionary<string,object>). Config: DeepMerge (default true).
    // Output: "merged" (IDictionary<string,object>); secondary overrides primary.

    [Fact]
    public async Task Merge_SecondaryOverridesPrimary_OnConflictingKey()
    {
        var inputs = new Dictionary<string, object>
        {
            ["primary"] = new Dictionary<string, object> { ["a"] = "first", ["b"] = "keep" },
            ["secondary"] = new Dictionary<string, object> { ["a"] = "second" }
        };
        var outputs = await new MergeObjectsComponent().ExecuteAsync(inputs, "{}", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        Assert.Equal("second", merged["a"]);
        Assert.Equal("keep", merged["b"]);
    }

    [Fact]
    public async Task Merge_UnionOfDistinctKeys_AllPresent()
    {
        var inputs = new Dictionary<string, object>
        {
            ["primary"] = new Dictionary<string, object> { ["x"] = 1 },
            ["secondary"] = new Dictionary<string, object> { ["y"] = 2 }
        };
        var outputs = await new MergeObjectsComponent().ExecuteAsync(inputs, "{}", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        Assert.Equal(2, merged.Count);
        Assert.True(merged.ContainsKey("x"));
        Assert.True(merged.ContainsKey("y"));
    }

    [Fact]
    public async Task Merge_DeepMerge_RecursivelyMergesNestedObjects()
    {
        var inputs = new Dictionary<string, object>
        {
            ["primary"] = new Dictionary<string, object>
            {
                ["nested"] = new Dictionary<string, object> { ["x"] = 1 }
            },
            ["secondary"] = new Dictionary<string, object>
            {
                ["nested"] = new Dictionary<string, object> { ["y"] = 2 }
            }
        };
        var outputs = await new MergeObjectsComponent().ExecuteAsync(
            inputs, """{"DeepMerge":true}""", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        var nested = (IDictionary<string, object>)merged["nested"];
        Assert.Equal(2, nested.Count);
        Assert.True(nested.ContainsKey("x"));
        Assert.True(nested.ContainsKey("y"));
    }

    [Fact]
    public async Task Merge_ShallowMerge_SecondaryNestedReplacesPrimary()
    {
        var inputs = new Dictionary<string, object>
        {
            ["primary"] = new Dictionary<string, object>
            {
                ["nested"] = new Dictionary<string, object> { ["x"] = 1 }
            },
            ["secondary"] = new Dictionary<string, object>
            {
                ["nested"] = new Dictionary<string, object> { ["y"] = 2 }
            }
        };
        var outputs = await new MergeObjectsComponent().ExecuteAsync(
            inputs, """{"DeepMerge":false}""", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        var nested = (IDictionary<string, object>)merged["nested"];
        Assert.False(nested.ContainsKey("x"));   // primary nested replaced wholesale
        Assert.True(nested.ContainsKey("y"));
    }

    [Fact]
    public async Task Merge_MissingPrimary_ReturnsSecondaryOnly()
    {
        var inputs = new Dictionary<string, object>
        {
            ["secondary"] = new Dictionary<string, object> { ["only"] = "value" }
        };
        var outputs = await new MergeObjectsComponent().ExecuteAsync(inputs, "{}", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        Assert.Single(merged);
        Assert.Equal("value", merged["only"]);
    }

    [Fact]
    public async Task Merge_BothMissing_ReturnsEmpty()
    {
        var outputs = await new MergeObjectsComponent().ExecuteAsync(new(), "{}", default);
        var merged = (IDictionary<string, object>)outputs["merged"];
        Assert.Empty(merged);
    }

    // ── GetPropComponent ──────────────────────────────────────────────────────
    // Input: "object". Config: Path (dot notation), DefaultValue. Output: "value".

    [Fact]
    public async Task GetProp_TopLevelPath_ReturnsValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object> { ["name"] = "Bob" }
        };
        var outputs = await new GetPropComponent().ExecuteAsync(
            inputs, """{"Path":"name"}""", default);
        Assert.Equal("Bob", outputs["value"]);
    }

    [Fact]
    public async Task GetProp_NestedDotPath_ResolvesValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object>
            {
                ["user"] = new Dictionary<string, object> { ["email"] = "a@b.com" }
            }
        };
        var outputs = await new GetPropComponent().ExecuteAsync(
            inputs, """{"Path":"user.email"}""", default);
        Assert.Equal("a@b.com", outputs["value"]);
    }

    [Fact]
    public async Task GetProp_MissingPath_ReturnsDefaultValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object> { ["name"] = "Bob" }
        };
        var outputs = await new GetPropComponent().ExecuteAsync(
            inputs, """{"Path":"missing","DefaultValue":"N/A"}""", default);
        Assert.Equal("N/A", outputs["value"]);
    }

    [Fact]
    public async Task GetProp_MissingPathNoDefault_ReturnsEmptyString()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object> { ["name"] = "Bob" }
        };
        var outputs = await new GetPropComponent().ExecuteAsync(
            inputs, """{"Path":"missing"}""", default);
        Assert.Equal(string.Empty, outputs["value"]);
    }

    [Fact]
    public async Task GetProp_EmptyPath_ReturnsDefault()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object> { ["name"] = "Bob" }
        };
        var outputs = await new GetPropComponent().ExecuteAsync(
            inputs, """{"Path":"","DefaultValue":"fallback"}""", default);
        Assert.Equal("fallback", outputs["value"]);
    }

    // ── SetPropComponent ──────────────────────────────────────────────────────
    // Inputs: "object", "value". Config: Path, CreateMissing (default true). Output: "result".

    [Fact]
    public async Task SetProp_TopLevelLeaf_SetsValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object>(),
            ["value"] = "hi"
        };
        var outputs = await new SetPropComponent().ExecuteAsync(
            inputs, """{"Path":"greeting"}""", default);
        var result = (IDictionary<string, object>)outputs["result"];
        Assert.Equal("hi", result["greeting"]);
    }

    [Fact]
    public async Task SetProp_CreateMissing_BuildsNestedPath()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object>(),
            ["value"] = 42
        };
        var outputs = await new SetPropComponent().ExecuteAsync(
            inputs, """{"Path":"a.b.c","CreateMissing":true}""", default);
        var result = (IDictionary<string, object>)outputs["result"];
        var a = (IDictionary<string, object>)result["a"];
        var b = (IDictionary<string, object>)a["b"];
        Assert.Equal(42, b["c"]);
    }

    [Fact]
    public async Task SetProp_CreateMissingFalse_StopsAtGap()
    {
        var inputs = new Dictionary<string, object>
        {
            ["object"] = new Dictionary<string, object>(),
            ["value"] = "x"
        };
        var outputs = await new SetPropComponent().ExecuteAsync(
            inputs, """{"Path":"a.b","CreateMissing":false}""", default);
        var result = (IDictionary<string, object>)outputs["result"];
        Assert.False(result.ContainsKey("a"));   // gap not created
    }

    [Fact]
    public async Task SetProp_NoObjectInput_StartsFromEmptyObject()
    {
        var inputs = new Dictionary<string, object> { ["value"] = "v" };
        var outputs = await new SetPropComponent().ExecuteAsync(
            inputs, """{"Path":"k"}""", default);
        var result = (IDictionary<string, object>)outputs["result"];
        Assert.Equal("v", result["k"]);
    }
}
