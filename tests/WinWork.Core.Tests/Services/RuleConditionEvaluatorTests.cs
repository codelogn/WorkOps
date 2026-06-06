using System.Text.Json;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class RuleConditionEvaluatorTests
{
    private readonly RuleConditionEvaluator _sut = new();

    private static LinkRule Rule(string conditionsJson, string logic = "AND") => new()
    {
        ConditionsJson = conditionsJson,
        ConditionLogic = logic
    };

    private static string Condition(string field, string op, string value) =>
        JsonSerializer.Serialize(new[] { new { Field = field, Operator = op, Value = value } });

    private static string Conditions(params (string Field, string Op, string Value)[] items) =>
        JsonSerializer.Serialize(items.Select(i => new { Field = i.Field, Operator = i.Op, Value = i.Value }));

    // ── Empty / malformed ──────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_EmptyConditionsList_ReturnsTrue()
    {
        var link = new LinkBuilder().Build();
        Assert.True(_sut.Evaluate(Rule("[]"), link, null));
    }

    [Fact]
    public void Evaluate_MalformedConditionsJson_ReturnsFalse()
    {
        var link = new LinkBuilder().Build();
        Assert.False(_sut.Evaluate(Rule("NOT_JSON"), link, null));
    }

    [Fact]
    public void Evaluate_NullConditionsList_ReturnsTrue()
    {
        var link = new LinkBuilder().Build();
        Assert.True(_sut.Evaluate(Rule("null"), link, null));
    }

    // ── Operator: Contains ────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_Contains_SubstringPresent_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("Hello World").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "Contains", "world")), link, null));
    }

    [Fact]
    public void Evaluate_Contains_SubstringAbsent_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("Hello World").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "Contains", "xyz")), link, null));
    }

    [Fact]
    public void Evaluate_NotContains_SubstringAbsent_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("Hello World").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "NotContains", "xyz")), link, null));
    }

    [Fact]
    public void Evaluate_NotContains_SubstringPresent_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("Hello World").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "NotContains", "world")), link, null));
    }

    // ── Operator: Equals / NotEquals ──────────────────────────────────────────

    [Fact]
    public void Evaluate_Equals_CaseInsensitive_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("MyLink").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "Equals", "mylink")), link, null));
    }

    [Fact]
    public void Evaluate_Equals_DifferentValue_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("MyLink").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "Equals", "other")), link, null));
    }

    [Fact]
    public void Evaluate_NotEquals_DifferentValue_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("MyLink").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "NotEquals", "other")), link, null));
    }

    [Fact]
    public void Evaluate_NotEquals_SameValue_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("MyLink").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "NotEquals", "mylink")), link, null));
    }

    // ── Operator: StartsWith / EndsWith ───────────────────────────────────────

    [Fact]
    public void Evaluate_StartsWith_MatchingPrefix_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("HelloWorld").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "StartsWith", "Hello")), link, null));
    }

    [Fact]
    public void Evaluate_StartsWith_NonMatchingPrefix_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("HelloWorld").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "StartsWith", "World")), link, null));
    }

    [Fact]
    public void Evaluate_EndsWith_MatchingSuffix_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("HelloWorld").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "EndsWith", "World")), link, null));
    }

    [Fact]
    public void Evaluate_EndsWith_NonMatchingSuffix_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("HelloWorld").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "EndsWith", "Hello")), link, null));
    }

    // ── Operator: IsEmpty / IsNotEmpty ────────────────────────────────────────

    [Fact]
    public void Evaluate_IsEmpty_NullField_ReturnsTrue()
    {
        var link = new LinkBuilder().WithDescription(null).Build();
        Assert.True(_sut.Evaluate(Rule(Condition("description", "IsEmpty", "")), link, null));
    }

    [Fact]
    public void Evaluate_IsEmpty_NonEmptyField_ReturnsFalse()
    {
        var link = new LinkBuilder().WithDescription("something").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("description", "IsEmpty", "")), link, null));
    }

    [Fact]
    public void Evaluate_IsNotEmpty_NonEmptyField_ReturnsTrue()
    {
        var link = new LinkBuilder().WithDescription("something").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("description", "IsNotEmpty", "")), link, null));
    }

    // ── Operator: GreaterThan / LessThan ─────────────────────────────────────

    [Fact]
    public void Evaluate_GreaterThan_LargerAccessCount_ReturnsTrue()
    {
        var link = new LinkBuilder().WithAccessCount(10).Build();
        Assert.True(_sut.Evaluate(Rule(Condition("accesscount", "GreaterThan", "5")), link, null));
    }

    [Fact]
    public void Evaluate_GreaterThan_SmallerAccessCount_ReturnsFalse()
    {
        var link = new LinkBuilder().WithAccessCount(3).Build();
        Assert.False(_sut.Evaluate(Rule(Condition("accesscount", "GreaterThan", "5")), link, null));
    }

    [Fact]
    public void Evaluate_LessThan_SmallerAccessCount_ReturnsTrue()
    {
        var link = new LinkBuilder().WithAccessCount(2).Build();
        Assert.True(_sut.Evaluate(Rule(Condition("accesscount", "LessThan", "5")), link, null));
    }

    [Fact]
    public void Evaluate_LessThan_LargerAccessCount_ReturnsFalse()
    {
        var link = new LinkBuilder().WithAccessCount(10).Build();
        Assert.False(_sut.Evaluate(Rule(Condition("accesscount", "LessThan", "5")), link, null));
    }

    [Fact]
    public void Evaluate_GreaterThan_NonNumericValues_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("text").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "GreaterThan", "5")), link, null));
    }

    // ── Operator: Regex ───────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_Regex_MatchingPattern_ReturnsTrue()
    {
        var link = new LinkBuilder().WithUrl("https://example.com/page").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("url", "Regex", @"https?://\w+\.\w+")), link, null));
    }

    [Fact]
    public void Evaluate_Regex_NonMatchingPattern_ReturnsFalse()
    {
        var link = new LinkBuilder().WithUrl("ftp://example.com").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("url", "Regex", @"^https://")), link, null));
    }

    [Fact]
    public void Evaluate_Regex_InvalidPattern_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("test").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("name", "Regex", "[invalid")), link, null));
    }

    // ── Operator: JsonPath ────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_JsonPath_ExistingKey_ReturnsTrue()
    {
        var link = new LinkBuilder().WithNotes(@"{""foo"":""bar""}").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("notes", "JsonPath", "foo")), link, null));
    }

    [Fact]
    public void Evaluate_JsonPath_MissingKey_ReturnsFalse()
    {
        var link = new LinkBuilder().WithNotes(@"{""foo"":""bar""}").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("notes", "JsonPath", "missing")), link, null));
    }

    [Fact]
    public void Evaluate_JsonPath_ValueComparison_Matches_ReturnsTrue()
    {
        var link = new LinkBuilder().WithNotes(@"{""status"":""active""}").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("notes", "JsonPath", "status = active")), link, null));
    }

    [Fact]
    public void Evaluate_JsonPath_ValueComparison_Mismatch_ReturnsFalse()
    {
        var link = new LinkBuilder().WithNotes(@"{""status"":""inactive""}").Build();
        Assert.False(_sut.Evaluate(Rule(Condition("notes", "JsonPath", "status = active")), link, null));
    }

    [Fact]
    public void Evaluate_JsonPath_EmptyJson_ReturnsFalse()
    {
        var link = new LinkBuilder().WithNotes(null).Build();
        Assert.False(_sut.Evaluate(Rule(Condition("notes", "JsonPath", "foo")), link, null));
    }

    // ── AND / OR logic ────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_AndLogic_AllTrue_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("Hello").WithUrl("https://example.com").Build();
        var conditions = Conditions(("name", "Contains", "Hello"), ("url", "Contains", "example"));
        Assert.True(_sut.Evaluate(Rule(conditions, "AND"), link, null));
    }

    [Fact]
    public void Evaluate_AndLogic_OneFalse_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("Hello").WithUrl("https://example.com").Build();
        var conditions = Conditions(("name", "Contains", "Hello"), ("url", "Contains", "missing"));
        Assert.False(_sut.Evaluate(Rule(conditions, "AND"), link, null));
    }

    [Fact]
    public void Evaluate_OrLogic_OneTrue_ReturnsTrue()
    {
        var link = new LinkBuilder().WithName("Hello").WithUrl("https://example.com").Build();
        var conditions = Conditions(("name", "Contains", "Hello"), ("url", "Contains", "missing"));
        Assert.True(_sut.Evaluate(Rule(conditions, "OR"), link, null));
    }

    [Fact]
    public void Evaluate_OrLogic_AllFalse_ReturnsFalse()
    {
        var link = new LinkBuilder().WithName("Hello").WithUrl("https://example.com").Build();
        var conditions = Conditions(("name", "Contains", "xyz"), ("url", "Contains", "missing"));
        Assert.False(_sut.Evaluate(Rule(conditions, "OR"), link, null));
    }

    // ── Field mapping ─────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_FieldMapping_Name_Works()
    {
        var link = new LinkBuilder().WithName("LinkName").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("name", "Equals", "LinkName")), link, null));
    }

    [Fact]
    public void Evaluate_FieldMapping_Url_Works()
    {
        var link = new LinkBuilder().WithUrl("https://test.com").Build();
        Assert.True(_sut.Evaluate(Rule(Condition("url", "Equals", "https://test.com")), link, null));
    }

    [Fact]
    public void Evaluate_FieldMapping_Content_Works()
    {
        var link = new LinkBuilder().Build();
        Assert.True(_sut.Evaluate(Rule(Condition("content", "Contains", "fetched")), link, "fetched content"));
    }

    [Fact]
    public void Evaluate_FieldMapping_UnknownField_ReturnsFalse()
    {
        var link = new LinkBuilder().Build();
        Assert.False(_sut.Evaluate(Rule(Condition("unknownfield", "Equals", "anything")), link, null));
    }

    [Fact]
    public void Evaluate_FieldMapping_Type_Works()
    {
        var link = new LinkBuilder().WithType(LinkType.WebUrl).Build();
        Assert.True(_sut.Evaluate(Rule(Condition("type", "Equals", "WebUrl")), link, null));
    }
}
