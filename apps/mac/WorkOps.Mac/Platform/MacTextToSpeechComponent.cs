using System.Text.Json;
using WinWork.Core.Interfaces;

namespace WorkOps.Mac.Platform;

public sealed class MacTextToSpeechComponent(IMacProcess process) : IAppComponent
{
    public async Task<Dictionary<string, object>> ExecuteAsync(Dictionary<string, object> inputs,
        string configuration, CancellationToken cancellationToken = default)
    {
        using var config = JsonDocument.Parse(configuration);
        var text = config.RootElement.TryGetProperty("Text", out var value) ? value.GetString() ?? "" : "";
        foreach (var entry in inputs) text = text.Replace("{" + entry.Key + "}", entry.Value?.ToString() ?? "");
        if (string.IsNullOrWhiteSpace(text)) return new() { ["Success"] = false, ["Error"] = "Text is required" };
        // stdin prevents text beginning with '-' from being interpreted as command options.
        var result = await process.RunAsync("/usr/bin/say", [], text, cancellationToken);
        return new() { ["Success"] = result.ExitCode == 0, ["Text"] = text, ["Voice"] = "Default" };
    }
}
