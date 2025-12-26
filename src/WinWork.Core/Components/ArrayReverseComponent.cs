using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Reverse array order.
/// </summary>
public class ArrayReverseComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var items = ExtractArray(inputs);
        var reversed = items.Reverse().ToArray();

        return Task.FromResult(new Dictionary<string, object>
        {
            ["reversed"] = reversed,
            ["count"] = reversed.Length
        });
    }

    private static IEnumerable<string> ExtractArray(Dictionary<string, object> inputs)
    {
        if (inputs.TryGetValue("items", out var value))
        {
            if (value is JsonElement element && element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                {
                    yield return item.ToString();
                }
                yield break;
            }

            if (value is IEnumerable<object> enumerable)
            {
                foreach (var item in enumerable)
                {
                    yield return item?.ToString() ?? string.Empty;
                }
                yield break;
            }
        }
    }
}
