using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class TryCatchComponentTests
{
    private static Task<Dictionary<string, object>> Run(object? input, object? error, bool rethrow) =>
        new TryCatchComponent().ExecuteAsync(
            BuildInputs(input, error),
            JsonSerializer.Serialize(new { Rethrow = rethrow }));

    private static Dictionary<string, object> BuildInputs(object? input, object? error)
    {
        var dict = new Dictionary<string, object>();
        if (input != null) dict["input"] = input;
        if (error != null) dict["error"] = error;
        return dict;
    }

    [Fact]
    public async Task Execute_NoError_SuccessTrue()
    {
        var result = await Run("my value", null, false);
        Assert.True((bool)result["success"]);
    }

    [Fact]
    public async Task Execute_NoError_ResultIsInput()
    {
        var result = await Run("my value", null, false);
        Assert.Equal("my value", result["result"]);
    }

    [Fact]
    public async Task Execute_NoError_CaughtErrorIsEmpty()
    {
        var result = await Run("my value", null, false);
        Assert.Equal(string.Empty, result["caughtError"]);
    }

    [Fact]
    public async Task Execute_WithError_SuccessFalse()
    {
        var result = await Run("my value", "Something went wrong", false);
        Assert.False((bool)result["success"]);
    }

    [Fact]
    public async Task Execute_WithError_RethrowFalse_DoesNotThrow()
    {
        var result = await Run("my value", "error msg", false);
        Assert.False((bool)result["success"]);
        Assert.Equal("error msg", result["caughtError"]);
    }

    [Fact]
    public async Task Execute_WithError_CaughtErrorPopulated()
    {
        var result = await Run(null, "Caught this error", false);
        Assert.Equal("Caught this error", result["caughtError"]);
    }

    [Fact]
    public async Task Execute_WithError_RethrowTrue_ThrowsException()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Run("value", "error occurred", true));
    }

    [Fact]
    public async Task Execute_WithError_RethrowTrue_ExceptionContainsMessage()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Run("value", "specific error text", true));
        Assert.Contains("specific error text", ex.Message);
    }

    [Fact]
    public async Task Execute_NoInputNoError_SuccessTrue()
    {
        var result = await new TryCatchComponent().ExecuteAsync(
            new Dictionary<string, object>(),
            JsonSerializer.Serialize(new { Rethrow = false }));
        Assert.True((bool)result["success"]);
    }
}
