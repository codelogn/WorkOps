using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Handle an error payload and continue.
/// </summary>
public class TryCatchComponent : IAppComponent
{
    private class Config
    {
        public bool Rethrow { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var error = inputs.TryGetValue("error", out var err) ? err : null;
        var value = inputs.TryGetValue("input", out var input) ? input : null;

        if (error != null && config.Rethrow)
        {
            throw new InvalidOperationException(error.ToString() ?? "Unknown error");
        }

        var success = error == null;
        var result = success ? value : null;

        return Task.FromResult(new Dictionary<string, object>
        {
            ["success"] = success,
            ["result"] = result ?? string.Empty,
            ["caughtError"] = error ?? string.Empty
        });
    }
}
