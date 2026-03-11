using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinWork.Models;

namespace WinWork.Core.Services;

public class RuleConditionEvaluator
{
    public bool Evaluate(LinkRule rule, Link link, string? content)
    {
        List<ConditionEntry>? conditions;
        try
        {
            conditions = JsonSerializer.Deserialize<List<ConditionEntry>>(rule.ConditionsJson);
        }
        catch
        {
            Debug.WriteLine($"RuleConditionEvaluator: Failed to parse ConditionsJson for rule {rule.Id}");
            return false;
        }

        if (conditions == null || conditions.Count == 0)
            return true; // No conditions = always match

        var results = conditions.Select(c => EvaluateCondition(c, link, content)).ToList();

        return rule.ConditionLogic.Equals("OR", StringComparison.OrdinalIgnoreCase)
            ? results.Any(r => r)
            : results.All(r => r);
    }

    private static bool EvaluateCondition(ConditionEntry condition, Link link, string? content)
    {
        var fieldValue = GetFieldValue(condition.Field, link, content);
        var target = condition.Value ?? "";

        try
        {
            return condition.Operator switch
            {
                "Contains" => fieldValue?.Contains(target, StringComparison.OrdinalIgnoreCase) == true,
                "NotContains" => fieldValue?.Contains(target, StringComparison.OrdinalIgnoreCase) != true,
                "Equals" => string.Equals(fieldValue, target, StringComparison.OrdinalIgnoreCase),
                "NotEquals" => !string.Equals(fieldValue, target, StringComparison.OrdinalIgnoreCase),
                "StartsWith" => fieldValue?.StartsWith(target, StringComparison.OrdinalIgnoreCase) == true,
                "EndsWith" => fieldValue?.EndsWith(target, StringComparison.OrdinalIgnoreCase) == true,
                "Regex" => fieldValue != null && Regex.IsMatch(fieldValue, target, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2)),
                "JsonPath" => EvaluateJsonPath(fieldValue, target),
                "GreaterThan" => CompareNumeric(fieldValue, target) > 0,
                "LessThan" => CompareNumeric(fieldValue, target) < 0,
                "IsEmpty" => string.IsNullOrWhiteSpace(fieldValue),
                "IsNotEmpty" => !string.IsNullOrWhiteSpace(fieldValue),
                _ => false
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RuleConditionEvaluator: Error evaluating condition {condition.Field} {condition.Operator}: {ex.Message}");
            return false;
        }
    }

    private static string? GetFieldValue(string? field, Link link, string? content)
    {
        return field?.ToLowerInvariant() switch
        {
            "name" => link.Name,
            "url" => link.Url,
            "description" => link.Description,
            "notes" => link.Notes,
            "type" => link.Type.ToString(),
            "content" => content,
            "accesscount" => link.AccessCount.ToString(),
            "status" => link.Status,
            "command" => link.Command,
            _ => null
        };
    }

    private static bool EvaluateJsonPath(string? json, string expression)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            // Simple dot-path evaluation: "key.subkey" checks existence
            var parts = expression.Split('=', 2);
            var path = parts[0].Trim();
            var element = doc.RootElement;

            foreach (var segment in path.Split('.'))
            {
                if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(segment, out var child))
                    element = child;
                else
                    return false;
            }

            // If no "=value" part, just check existence
            if (parts.Length == 1)
                return true;

            var expected = parts[1].Trim();
            return element.ToString()?.Equals(expected, StringComparison.OrdinalIgnoreCase) == true;
        }
        catch
        {
            return false;
        }
    }

    private static int CompareNumeric(string? a, string? b)
    {
        if (double.TryParse(a, out var va) && double.TryParse(b, out var vb))
            return va.CompareTo(vb);
        return 0;
    }
}

public class ConditionEntry
{
    public string? Field { get; set; }
    public string? Operator { get; set; }
    public string? Value { get; set; }
}
