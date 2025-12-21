using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component for conditional branching
/// </summary>
public class ConditionComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<ConditionConfig>(configuration);
        if (config == null)
            throw new InvalidOperationException("Invalid Condition configuration");

        // Get the variable value to check
        var variableValue = inputs.ContainsKey(config.Variable)
            ? inputs[config.Variable]?.ToString() ?? string.Empty
            : string.Empty;

        bool conditionMet = EvaluateCondition(variableValue, config.Operator, config.Value);

        return Task.FromResult(new Dictionary<string, object>
        {
            { "ConditionMet", conditionMet },
            { "CheckedValue", variableValue },
            { "Operator", config.Operator },
            { "ExpectedValue", config.Value }
        });
    }

    private bool EvaluateCondition(string actualValue, string operatorType, string expectedValue)
    {
        switch (operatorType.ToLower())
        {
            case "equals":
            case "==":
                return actualValue.Equals(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "notequals":
            case "!=":
                return !actualValue.Equals(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "contains":
                return actualValue.Contains(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "notcontains":
                return !actualValue.Contains(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "startswith":
                return actualValue.StartsWith(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "endswith":
                return actualValue.EndsWith(expectedValue, StringComparison.OrdinalIgnoreCase);

            case "isempty":
                return string.IsNullOrWhiteSpace(actualValue);

            case "isnotempty":
                return !string.IsNullOrWhiteSpace(actualValue);

            case "greaterthan":
            case ">":
                if (double.TryParse(actualValue, out var actual1) && double.TryParse(expectedValue, out var expected1))
                    return actual1 > expected1;
                return false;

            case "lessthan":
            case "<":
                if (double.TryParse(actualValue, out var actual2) && double.TryParse(expectedValue, out var expected2))
                    return actual2 < expected2;
                return false;

            case "regex":
                try
                {
                    return Regex.IsMatch(actualValue, expectedValue);
                }
                catch
                {
                    return false;
                }

            default:
                throw new NotSupportedException($"Operator '{operatorType}' is not supported");
        }
    }
}

public class ConditionConfig
{
    public string Variable { get; set; } = string.Empty;
    public string Operator { get; set; } = "equals"; // equals, notequals, contains, notcontains, startswith, endswith, isempty, isnotempty, greaterthan, lessthan, regex
    public string Value { get; set; } = string.Empty;
}
