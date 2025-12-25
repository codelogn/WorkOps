using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DynamicExpresso;

namespace WinWork.Core.Services;

/// <summary>
/// Expression evaluator service supporting Power Automate-style expressions.
/// Expressions are wrapped in @{...} syntax.
/// </summary>
public interface IExpressionEvaluator
{
    /// <summary>
    /// Evaluates an expression string, resolving @{...} expressions.
    /// </summary>
    /// <param name="expression">The expression to evaluate (e.g., "@{variables.count + 1}")</param>
    /// <param name="context">The execution context containing variables and outputs</param>
    /// <returns>The evaluated result</returns>
    object? Evaluate(string expression, ExpressionContext context);

    /// <summary>
    /// Evaluates an expression and returns a boolean result.
    /// </summary>
    bool EvaluateCondition(string expression, ExpressionContext context);

    /// <summary>
    /// Replaces all @{...} expressions in a string with their evaluated values.
    /// </summary>
    string InterpolateString(string template, ExpressionContext context);
}

/// <summary>
/// Context object passed to expressions containing variables, outputs, and inputs.
/// </summary>
public class ExpressionContext
{
    /// <summary>
    /// Global workflow variables (set via set_variable component).
    /// </summary>
    public Dictionary<string, object?> Variables { get; set; } = new();

    /// <summary>
    /// Outputs from previous steps, keyed by step name.
    /// Example: outputs["GetData"]["response"]
    /// </summary>
    public Dictionary<string, Dictionary<string, object?>> Outputs { get; set; } = new();

    /// <summary>
    /// Current step's input values.
    /// </summary>
    public Dictionary<string, object?> Inputs { get; set; } = new();

    /// <summary>
    /// Current loop item (when inside a loop).
    /// </summary>
    public object? Item { get; set; }

    /// <summary>
    /// Current loop index (when inside a loop).
    /// </summary>
    public int ItemIndex { get; set; }

    /// <summary>
    /// Execution run ID.
    /// </summary>
    public Guid ExecutionId { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Workflow/App ID being executed.
    /// </summary>
    public int AppId { get; set; }

    /// <summary>
    /// Current step name being executed.
    /// </summary>
    public string CurrentStepName { get; set; } = string.Empty;
}

/// <summary>
/// Implementation of IExpressionEvaluator using DynamicExpresso.
/// </summary>
public class ExpressionEvaluator : IExpressionEvaluator
{
    private static readonly Regex ExpressionPattern = new(@"@\{([^}]+)\}", RegexOptions.Compiled);

    public object? Evaluate(string expression, ExpressionContext context)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return null;

        // Check if it's a simple @{...} expression
        var match = ExpressionPattern.Match(expression);
        if (match.Success && match.Value == expression.Trim())
        {
            // Entire string is an expression
            return EvaluateInner(match.Groups[1].Value, context);
        }

        // If no expression markers, return as-is
        if (!expression.Contains("@{"))
            return expression;

        // Otherwise, interpolate
        return InterpolateString(expression, context);
    }

    public bool EvaluateCondition(string expression, ExpressionContext context)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return true; // No condition = always pass

        var result = Evaluate(expression, context);
        
        return result switch
        {
            bool b => b,
            int i => i != 0,
            string s => !string.IsNullOrEmpty(s) && s.ToLower() != "false",
            null => false,
            _ => true
        };
    }

    public string InterpolateString(string template, ExpressionContext context)
    {
        if (string.IsNullOrWhiteSpace(template))
            return template;

        return ExpressionPattern.Replace(template, match =>
        {
            try
            {
                var result = EvaluateInner(match.Groups[1].Value, context);
                return result?.ToString() ?? string.Empty;
            }
            catch
            {
                return match.Value; // Keep original on error
            }
        });
    }

    private object? EvaluateInner(string innerExpression, ExpressionContext context)
    {
        try
        {
            var interpreter = new Interpreter();

            // Register context objects
            interpreter.SetVariable("variables", new DynamicDictionary(context.Variables));
            interpreter.SetVariable("outputs", new OutputsDictionary(context.Outputs));
            interpreter.SetVariable("inputs", new DynamicDictionary(context.Inputs));
            interpreter.SetVariable("item", context.Item);
            interpreter.SetVariable("itemIndex", context.ItemIndex);
            interpreter.SetVariable("executionId", context.ExecutionId);
            interpreter.SetVariable("appId", context.AppId);
            interpreter.SetVariable("stepName", context.CurrentStepName);

            // Register built-in functions
            RegisterBuiltInFunctions(interpreter);

            // Parse and evaluate
            return interpreter.Eval(innerExpression);
        }
        catch (Exception ex)
        {
            // Log but don't throw - return the original expression or null
            System.Diagnostics.Debug.WriteLine($"Expression evaluation failed: {innerExpression} - {ex.Message}");
            return null;
        }
    }

    private void RegisterBuiltInFunctions(Interpreter interpreter)
    {
        // String functions
        interpreter.SetFunction("concat", (Func<object[], string>)(args => string.Join("", args)));
        interpreter.SetFunction("length", (Func<string, int>)(s => s?.Length ?? 0));
        interpreter.SetFunction("substring", (Func<string, int, int, string>)((s, start, len) => s?.Substring(start, Math.Min(len, s.Length - start)) ?? ""));
        interpreter.SetFunction("toUpper", (Func<string, string>)(s => s?.ToUpper() ?? ""));
        interpreter.SetFunction("toLower", (Func<string, string>)(s => s?.ToLower() ?? ""));
        interpreter.SetFunction("trim", (Func<string, string>)(s => s?.Trim() ?? ""));
        interpreter.SetFunction("replace", (Func<string, string, string, string>)((s, old, @new) => s?.Replace(old, @new) ?? ""));
        interpreter.SetFunction("contains", (Func<string, string, bool>)((s, sub) => s?.Contains(sub) ?? false));
        interpreter.SetFunction("startsWith", (Func<string, string, bool>)((s, sub) => s?.StartsWith(sub) ?? false));
        interpreter.SetFunction("endsWith", (Func<string, string, bool>)((s, sub) => s?.EndsWith(sub) ?? false));
        interpreter.SetFunction("split", (Func<string, string, string[]>)((s, sep) => s?.Split(sep) ?? Array.Empty<string>()));

        // Date functions
        interpreter.SetFunction("now", (Func<DateTime>)(() => DateTime.Now));
        interpreter.SetFunction("utcNow", (Func<DateTime>)(() => DateTime.UtcNow));
        interpreter.SetFunction("formatDateTime", (Func<DateTime, string, string>)((dt, fmt) => dt.ToString(fmt)));
        interpreter.SetFunction("addDays", (Func<DateTime, int, DateTime>)((dt, days) => dt.AddDays(days)));
        interpreter.SetFunction("addHours", (Func<DateTime, int, DateTime>)((dt, hours) => dt.AddHours(hours)));
        interpreter.SetFunction("addMinutes", (Func<DateTime, int, DateTime>)((dt, mins) => dt.AddMinutes(mins)));

        // Math functions
        interpreter.SetFunction("abs", (Func<double, double>)(Math.Abs));
        interpreter.SetFunction("round", (Func<double, int, double>)((v, d) => Math.Round(v, d)));
        interpreter.SetFunction("floor", (Func<double, double>)(Math.Floor));
        interpreter.SetFunction("ceiling", (Func<double, double>)(Math.Ceiling));
        interpreter.SetFunction("min", (Func<double, double, double>)(Math.Min));
        interpreter.SetFunction("max", (Func<double, double, double>)(Math.Max));

        // Conversion functions
        interpreter.SetFunction("int", (Func<object, int>)(o => Convert.ToInt32(o)));
        interpreter.SetFunction("float", (Func<object, double>)(o => Convert.ToDouble(o)));
        interpreter.SetFunction("string", (Func<object, string>)(o => o?.ToString() ?? ""));
        interpreter.SetFunction("bool", (Func<object, bool>)(o => Convert.ToBoolean(o)));

        // Null handling
        interpreter.SetFunction("coalesce", (Func<object, object, object>)((a, b) => a ?? b));
        interpreter.SetFunction("isNull", (Func<object, bool>)(o => o == null));
        interpreter.SetFunction("isEmpty", (Func<object, bool>)(o => o == null || (o is string s && string.IsNullOrEmpty(s))));

        // JSON functions
        interpreter.SetFunction("json", (Func<object, string>)(o => System.Text.Json.JsonSerializer.Serialize(o)));
        interpreter.SetFunction("parseJson", (Func<string, object?>)(s => System.Text.Json.JsonSerializer.Deserialize<object>(s)));
    }
}

/// <summary>
/// Dynamic dictionary wrapper for expression access.
/// </summary>
public class DynamicDictionary
{
    private readonly Dictionary<string, object?> _dict;

    public DynamicDictionary(Dictionary<string, object?> dict)
    {
        _dict = dict ?? new Dictionary<string, object?>();
    }

    public object? this[string key]
    {
        get => _dict.TryGetValue(key, out var value) ? value : null;
        set => _dict[key] = value;
    }

    public bool ContainsKey(string key) => _dict.ContainsKey(key);
    public object? Get(string key) => this[key];
}

/// <summary>
/// Outputs dictionary wrapper for step outputs access.
/// </summary>
public class OutputsDictionary
{
    private readonly Dictionary<string, Dictionary<string, object?>> _outputs;

    public OutputsDictionary(Dictionary<string, Dictionary<string, object?>> outputs)
    {
        _outputs = outputs ?? new Dictionary<string, Dictionary<string, object?>>();
    }

    public DynamicDictionary this[string stepName]
    {
        get => new DynamicDictionary(_outputs.TryGetValue(stepName, out var outputs) ? outputs : new Dictionary<string, object?>());
    }

    public bool ContainsKey(string stepName) => _outputs.ContainsKey(stepName);
}
