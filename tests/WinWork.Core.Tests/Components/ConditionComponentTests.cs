using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class ConditionComponentTests
{
    private readonly ConditionComponent _sut = new();

    private static Task<Dictionary<string, object>> Run(string variable, object? value, string op, string expected)
    {
        var inputs = value != null
            ? new Dictionary<string, object> { [variable] = value }
            : new Dictionary<string, object>();

        var config = JsonSerializer.Serialize(new { Variable = variable, Operator = op, Value = expected });
        return new ConditionComponent().ExecuteAsync(inputs, config);
    }

    [Theory]
    [InlineData("hello", "Equals", "hello", true)]
    [InlineData("hello", "Equals", "HELLO", true)]
    [InlineData("hello", "Equals", "world", false)]
    [InlineData("hello", "==", "hello", true)]
    public async Task Equals_VariousInputs_ReturnsExpected(string actual, string op, string expected, bool expectedResult)
    {
        var result = await Run("myVar", actual, op, expected);
        Assert.Equal(expectedResult, result["ConditionMet"]);
    }

    [Theory]
    [InlineData("hello", "NotEquals", "world", true)]
    [InlineData("hello", "NotEquals", "hello", false)]
    [InlineData("hello", "!=", "world", true)]
    public async Task NotEquals_VariousInputs_ReturnsExpected(string actual, string op, string expected, bool expectedResult)
    {
        var result = await Run("myVar", actual, op, expected);
        Assert.Equal(expectedResult, result["ConditionMet"]);
    }

    [Fact]
    public async Task Contains_SubstringPresent_ReturnsTrue()
    {
        var result = await Run("myVar", "Hello World", "Contains", "world");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task Contains_SubstringAbsent_ReturnsFalse()
    {
        var result = await Run("myVar", "Hello World", "Contains", "xyz");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task NotContains_SubstringAbsent_ReturnsTrue()
    {
        var result = await Run("myVar", "Hello", "NotContains", "xyz");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task StartsWith_MatchingPrefix_ReturnsTrue()
    {
        var result = await Run("myVar", "HelloWorld", "StartsWith", "Hello");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task StartsWith_NonMatchingPrefix_ReturnsFalse()
    {
        var result = await Run("myVar", "HelloWorld", "StartsWith", "World");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task EndsWith_MatchingSuffix_ReturnsTrue()
    {
        var result = await Run("myVar", "HelloWorld", "EndsWith", "World");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task EndsWith_NonMatchingSuffix_ReturnsFalse()
    {
        var result = await Run("myVar", "HelloWorld", "EndsWith", "Hello");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task IsEmpty_EmptyValue_ReturnsTrue()
    {
        var result = await Run("myVar", "", "IsEmpty", "");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task IsEmpty_NonEmptyValue_ReturnsFalse()
    {
        var result = await Run("myVar", "something", "IsEmpty", "");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task IsNotEmpty_NonEmptyValue_ReturnsTrue()
    {
        var result = await Run("myVar", "something", "IsNotEmpty", "");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task GreaterThan_LargerValue_ReturnsTrue()
    {
        var result = await Run("myVar", "10", "GreaterThan", "5");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task GreaterThan_SmallerValue_ReturnsFalse()
    {
        var result = await Run("myVar", "3", "GreaterThan", "5");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task LessThan_SmallerValue_ReturnsTrue()
    {
        var result = await Run("myVar", "2", "LessThan", "5");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task LessThan_LargerValue_ReturnsFalse()
    {
        var result = await Run("myVar", "10", "LessThan", "5");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task GreaterThan_NonNumericValues_ReturnsFalse()
    {
        var result = await Run("myVar", "abc", "GreaterThan", "5");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task Regex_ValidPatternMatch_ReturnsTrue()
    {
        var result = await Run("myVar", "test123", "Regex", @"\d+");
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task Regex_NoMatch_ReturnsFalse()
    {
        var result = await Run("myVar", "abcdef", "Regex", @"^\d+$");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task Regex_InvalidPattern_ReturnsFalse()
    {
        var result = await Run("myVar", "test", "Regex", "[invalid");
        Assert.False((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task MissingVariable_TreatedAsEmpty()
    {
        var inputs = new Dictionary<string, object>();
        var config = JsonSerializer.Serialize(new { Variable = "myVar", Operator = "IsEmpty", Value = "" });
        var result = await new ConditionComponent().ExecuteAsync(inputs, config);
        Assert.True((bool)result["ConditionMet"]);
    }

    [Fact]
    public async Task UnknownOperator_ThrowsNotSupportedException()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            Run("myVar", "value", "UnknownOp", "value"));
    }

    [Fact]
    public async Task Result_ContainsCheckedValue()
    {
        var result = await Run("myVar", "hello", "Equals", "hello");
        Assert.Equal("hello", result["CheckedValue"]);
    }
}
