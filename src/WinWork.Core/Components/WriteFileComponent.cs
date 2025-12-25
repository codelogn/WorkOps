using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Write text to a sandboxed path.
/// </summary>
public class WriteFileComponent : IAppComponent
{
    private class Config
    {
        public string? BasePath { get; set; }
        public string? RelativePath { get; set; }
        public bool Append { get; set; }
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
        var content = inputs.TryGetValue("content", out var body) ? body?.ToString() ?? string.Empty : string.Empty;

        if (string.IsNullOrWhiteSpace(basePath))
        {
            throw new InvalidOperationException("BasePath is required for write_file component.");
        }

        var fullBase = Path.GetFullPath(basePath);
        var targetPath = Path.GetFullPath(Path.Combine(fullBase, relative));

        if (!targetPath.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Access outside of the configured base path is not allowed.");
        }

        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (config.Append)
        {
            await File.AppendAllTextAsync(targetPath, content, cancellationToken);
        }
        else
        {
            await File.WriteAllTextAsync(targetPath, content, cancellationToken);
        }

        return new Dictionary<string, object>
        {
            ["written"] = true,
            ["fullPath"] = targetPath
        };
    }
}
