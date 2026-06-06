using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that performs mathematical operations on numbers
/// </summary>
public class MathOperationComponent : IAppComponent
{
    private readonly ILogger<MathOperationComponent>? _logger;

    public MathOperationComponent(ILogger<MathOperationComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<MathOperationConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        double num1 = inputs.ContainsKey("number1") ? Convert.ToDouble(inputs["number1"]) : 0;
        double num2 = inputs.ContainsKey("number2") ? Convert.ToDouble(inputs["number2"]) : 0;

        double result = config.Operation?.ToLower() switch
        {
            "add" => num1 + num2,
            "subtract" => num1 - num2,
            "multiply" => num1 * num2,
            "divide" => num2 != 0 ? num1 / num2 : 0,
            "power" => Math.Pow(num1, num2),
            "modulo" => num1 % num2,
            _ => num1 + num2
        };

        _logger?.LogDebug("MathOperationComponent: {Num1} {Operation} {Num2} = {Result}", 
            num1, config.Operation, num2, result);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = result,
            ["operation"] = config.Operation ?? "add"
        });
    }

    private class MathOperationConfig
    {
        public string? Operation { get; set; }
    }
}
