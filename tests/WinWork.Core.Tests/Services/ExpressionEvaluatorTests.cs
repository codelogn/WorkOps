using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class ExpressionEvaluatorTests
{
    private readonly ExpressionEvaluator _sut = new();

    private static ExpressionContext EmptyContext() => new();

    private static ExpressionContext ContextWithVariable(string name, object? value)
    {
        var ctx = new ExpressionContext();
        ctx.Variables[name] = value;
        return ctx;
    }

    // ── Evaluate ──────────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_NoAtBraceToken_ReturnsInputUnchanged()
    {
        var result = _sut.Evaluate("plain text", EmptyContext());
        Assert.Equal("plain text", result);
    }

    [Fact]
    public void Evaluate_EmptyExpression_ReturnsNull()
    {
        var result = _sut.Evaluate("", EmptyContext());
        Assert.Null(result);
    }

    [Fact]
    public void Evaluate_WhitespaceOnly_ReturnsNull()
    {
        var result = _sut.Evaluate("   ", EmptyContext());
        Assert.Null(result);
    }

    [Fact]
    public void Evaluate_SimpleArithmetic_ReturnsCorrectResult()
    {
        var result = _sut.Evaluate("@{1 + 2}", EmptyContext());
        Assert.Equal(3, result);
    }

    [Fact]
    public void Evaluate_VariableAccess_ReturnsValue()
    {
        var ctx = ContextWithVariable("count", 42);
        var result = _sut.Evaluate("@{variables[\"count\"]}", ctx);
        Assert.Equal(42, result);
    }

    [Fact]
    public void Evaluate_BuiltIn_toUpper_Works()
    {
        var result = _sut.Evaluate("@{toUpper(\"hello\")}", EmptyContext());
        Assert.Equal("HELLO", result);
    }

    [Fact]
    public void Evaluate_BuiltIn_toLower_Works()
    {
        var result = _sut.Evaluate("@{toLower(\"HELLO\")}", EmptyContext());
        Assert.Equal("hello", result);
    }

    [Fact]
    public void Evaluate_BuiltIn_abs_Works()
    {
        var result = _sut.Evaluate("@{abs(-5.0)}", EmptyContext());
        Assert.Equal(5.0, result);
    }

    [Fact]
    public void Evaluate_BuiltIn_length_Works()
    {
        var result = _sut.Evaluate("@{length(\"hello\")}", EmptyContext());
        Assert.Equal(5, result);
    }

    [Fact]
    public void Evaluate_BuiltIn_now_ReturnsDateTime()
    {
        var result = _sut.Evaluate("@{now()}", EmptyContext());
        Assert.IsType<DateTime>(result);
    }

    [Fact]
    public void Evaluate_BuiltIn_coalesce_ReturnsFirstNonNull()
    {
        var result = _sut.Evaluate("@{coalesce(null, \"fallback\")}", EmptyContext());
        Assert.Equal("fallback", result);
    }

    [Fact]
    public void Evaluate_MalformedExpression_ReturnsNull()
    {
        var result = _sut.Evaluate("@{this_does_not_exist_xyz_123()}", EmptyContext());
        Assert.Null(result);
    }

    // ── EvaluateCondition ──────────────────────────────────────────────────────

    [Fact]
    public void EvaluateCondition_EmptyExpression_ReturnsTrue()
    {
        Assert.True(_sut.EvaluateCondition("", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_WhitespaceOnly_ReturnsTrue()
    {
        Assert.True(_sut.EvaluateCondition("   ", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_TrueBoolExpression_ReturnsTrue()
    {
        Assert.True(_sut.EvaluateCondition("@{1 == 1}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_FalseBoolExpression_ReturnsFalse()
    {
        Assert.False(_sut.EvaluateCondition("@{1 == 2}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_NonZeroInt_ReturnsTrue()
    {
        Assert.True(_sut.EvaluateCondition("@{42}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_ZeroInt_ReturnsFalse()
    {
        Assert.False(_sut.EvaluateCondition("@{0}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_NonEmptyString_ReturnsTrue()
    {
        Assert.True(_sut.EvaluateCondition("@{\"hello\"}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_FalseString_ReturnsFalse()
    {
        Assert.False(_sut.EvaluateCondition("@{\"false\"}", EmptyContext()));
    }

    [Fact]
    public void EvaluateCondition_NullResult_ReturnsFalse()
    {
        Assert.False(_sut.EvaluateCondition("@{undefined_var_xyz}", EmptyContext()));
    }

    // ── InterpolateString ──────────────────────────────────────────────────────

    [Fact]
    public void InterpolateString_NoTokens_ReturnsUnchanged()
    {
        var result = _sut.InterpolateString("Hello World", EmptyContext());
        Assert.Equal("Hello World", result);
    }

    [Fact]
    public void InterpolateString_SingleToken_Replaced()
    {
        var result = _sut.InterpolateString("Value is @{1 + 1}", EmptyContext());
        Assert.Equal("Value is 2", result);
    }

    [Fact]
    public void InterpolateString_MultipleTokens_AllReplaced()
    {
        var result = _sut.InterpolateString("@{1 + 1} and @{2 + 2}", EmptyContext());
        Assert.Equal("2 and 4", result);
    }

    [Fact]
    public void InterpolateString_ErrorInToken_TokenBecomesEmpty()
    {
        // EvaluateInner swallows exceptions and returns null; null becomes "" in interpolation
        var result = _sut.InterpolateString("prefix @{invalid_function_xyz()} suffix", EmptyContext());
        Assert.Contains("prefix", result);
        Assert.Contains("suffix", result);
    }

    [Fact]
    public void InterpolateString_EmptyTemplate_ReturnsEmpty()
    {
        var result = _sut.InterpolateString("", EmptyContext());
        Assert.Equal("", result);
    }
}
