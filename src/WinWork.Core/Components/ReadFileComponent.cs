using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Read a text file from a sandboxed base path.
/// </summary>
public class ReadFileComponent : IAppComponent
{
    private class Config
    {
        public string? BasePath { get; set; }
        public string? RelativePath { get; set; }
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var basePath = config.BasePath ?? string.Empty;
        var relative = inputs.TryGetValue("relativePath", out var rel) ? rel?.ToString() : null;
        relative ??= config.RelativePath ?? string.Empty;

        if (string.IsNullOrWhiteSpace(basePath))
        {
            throw new InvalidOperationException("BasePath is required for read_file component.");
        }

        var fullBase = Path.GetFullPath(basePath);
        var targetPath = Path.GetFullPath(Path.Combine(fullBase, relative));

        if (!targetPath.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Access outside of the configured base path is not allowed.");
        }

        if (!File.Exists(targetPath))
        {
            return new Dictionary<string, object>
            {
                ["content"] = string.Empty,
                ["exists"] = false,
                ["fullPath"] = targetPath
            };
        }

        var content = await File.ReadAllTextAsync(targetPath, cancellationToken);
        return new Dictionary<string, object>
        {
            ["content"] = content,
            ["exists"] = true,
            ["fullPath"] = targetPath
        };
    }
}
