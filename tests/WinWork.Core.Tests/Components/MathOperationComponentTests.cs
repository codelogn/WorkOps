using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class MathOperationComponentTests
{
    private static Task<Dictionary<string, object>> Run(double a, double b, string operation)
    {
        var inputs = new Dictionary<string, object> { ["number1"] = a, ["number2"] = b };
        var config = JsonSerializer.Serialize(new { Operation = operation });
        return new MathOperationComponent().ExecuteAsync(inputs, config);
    }

    [Fact]
    public async Task Add_TwoPositiveNumbers_ReturnsSum()
    {
        var result = await Run(3, 4, "add");
        Assert.Equal(7.0, result["result"]);
    }

    [Fact]
    public async Task Subtract_Numbers_ReturnsDifference()
    {
        var result = await Run(10, 3, "subtract");
        Assert.Equal(7.0, result["result"]);
    }

    [Fact]
    public async Task Multiply_TwoNumbers_ReturnsProduct()
    {
        var result = await Run(3, 4, "multiply");
        Assert.Equal(12.0, result["result"]);
    }

    [Fact]
    public async Task Divide_ByNonZero_ReturnsQuotient()
    {
        var result = await Run(10, 2, "divide");
        Assert.Equal(5.0, result["result"]);
    }

    [Fact]
    public async Task Divide_ByZero_ReturnsZero()
    {
        var result = await Run(10, 0, "divide");
        Assert.Equal(0.0, result["result"]);
    }

    [Fact]
    public async Task Power_BaseAndExponent_ReturnsResult()
    {
        var result = await Run(2, 10, "power");
        Assert.Equal(1024.0, result["result"]);
    }

    [Fact]
    public async Task Modulo_TwoNumbers_ReturnsRemainder()
    {
        var result = await Run(10, 3, "modulo");
        Assert.Equal(1.0, result["result"]);
    }

    [Fact]
    public async Task UnknownOperation_DefaultsToAdd()
    {
        var result = await Run(3, 4, "unknown_op");
        Assert.Equal(7.0, result["result"]);
    }

    [Fact]
    public async Task MissingInputs_TreatedAsZero()
    {
        var inputs = new Dictionary<string, object>(); // no number1/number2
        var config = JsonSerializer.Serialize(new { Operation = "add" });
        var result = await new MathOperationComponent().ExecuteAsync(inputs, config);
        Assert.Equal(0.0, result["result"]);
    }

    [Fact]
    public async Task Result_ContainsOperationName()
    {
        var result = await Run(1, 1, "add");
        Assert.Equal("add", result["operation"]);
    }

    [Fact]
    public async Task Add_NegativeNumbers_ReturnsCorrectSum()
    {
        var result = await Run(-5, -3, "add");
        Assert.Equal(-8.0, result["result"]);
    }
}
