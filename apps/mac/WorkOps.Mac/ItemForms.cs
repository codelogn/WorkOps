using System.Globalization;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac;

/// <summary>Display name and one-line hint for each item type, in the Windows "Add item" order.</summary>
public sealed record ItemKind(LinkType Type, string Label, string Hint)
{
    public override string ToString() => Label;
}

/// <summary>Pure conversions between the Mac editor's text fields and the shared item configs.</summary>
public static class ItemForms
{
    public static readonly IReadOnlyList<ItemKind> Kinds =
    [
        new(LinkType.Folder, "Folder", "Organize items into groups"),
        new(LinkType.WebUrl, "Web URL", "Website or web page"),
        new(LinkType.FilePath, "File", "Local file or document"),
        new(LinkType.FolderPath, "Folder path", "Open a folder in Finder and/or the terminal"),
        new(LinkType.Application, "Application", "An app in /Applications or any program"),
        new(LinkType.Notes, "Notes", "Text notes and memos (plain text or Markdown)"),
        new(LinkType.Terminal, "Terminal", "Open the terminal and run a command"),
        new(LinkType.ToDo, "To do", "Task or reminder with a due time"),
        new(LinkType.WebView, "Web view", "A page to keep handy; opens in your default browser on Mac"),
        new(LinkType.Slideshow, "Slideshow", "A set of pages; opens each one in your browser on Mac"),
        new(LinkType.StickyNote, "Sticky note", "Quick note with its own colours"),
        new(LinkType.WebService, "Web service", "HTTP API call with headers, body and auth"),
        new(LinkType.Terminals, "Terminal workspace", "Several shells and SSH sessions opened together"),
        new(LinkType.Server, "Server", "SSH (Linux) or RDP (Windows) connection"),
        new(LinkType.Whiteboard, "Whiteboard", "Canvas for drawings, shapes and text"),
        new(LinkType.Spreadsheet, "Spreadsheet", "Grid with multiple sheet tabs")
    ];

    public static ItemKind KindFor(LinkType type) => Kinds.FirstOrDefault(k => k.Type == type) ?? new(type, type.ToString(), "");

    /// <summary>Shell choices for Terminal items (stored in the shared TerminalType column).</summary>
    public static readonly IReadOnlyList<string> Shells = ["Login shell", "zsh", "bash", "fish", "pwsh"];

    public static string ShellLabel(string? stored) => MacTerminalLauncher.MapShell(stored) switch
    {
        MacShell.Zsh => "zsh", MacShell.Bash => "bash", MacShell.Fish => "fish", MacShell.Pwsh => "pwsh", _ => "Login shell"
    };
    /// <summary>
    /// Value for the shared TerminalType column. An unchanged choice keeps the stored value; otherwise the Mac
    /// choice is stored as the Windows shell it maps from (Login shell → CMD, bash → Git Bash, pwsh → PowerShell)
    /// so the same item still opens on Windows. zsh and fish have no Windows shell and are stored by name.
    /// </summary>
    public static string? ShellToStore(string? label, string? original)
    {
        if (!string.IsNullOrWhiteSpace(original) && ShellLabel(original) == label) return original;
        return label switch { "bash" => "Git Bash", "pwsh" => "PowerShell", "zsh" => "zsh", "fish" => "fish", _ => "CMD" };
    }

    /// <summary>"Key: Value" lines ⇄ header items (sent exactly as the Windows item sends them).</summary>
    public static List<HttpHeaderItem> ParseHeaders(string? text)
    {
        var result = new List<HttpHeaderItem>();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var colon = line.IndexOf(':');
            if (colon <= 0) throw new ArgumentException($"Write each header as Name: value (\"{line}\").");
            result.Add(new HttpHeaderItem { Key = line[..colon].Trim(), Value = line[(colon + 1)..].Trim() });
        }
        return result;
    }
    public static string FormatHeaders(IEnumerable<HttpHeaderItem> headers) =>
        string.Join("\n", headers.Select(h => $"{h.Key}: {h.Value}"));

    /// <summary>"key=value" lines for form-data bodies.</summary>
    public static List<HttpFormField> ParseFormFields(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l =>
        {
            var eq = l.IndexOf('=');
            return eq <= 0 ? throw new ArgumentException($"Write each form field as name=value (\"{l}\").")
                : new HttpFormField { Key = l[..eq].Trim(), Value = l[(eq + 1)..] };
        }).ToList();
    public static string FormatFormFields(IEnumerable<HttpFormField> fields) => string.Join("\n", fields.Select(f => $"{f.Key}={f.Value}"));

    /// <summary>One URL per line into the first slideshow panel; the layout and the other panels are kept.</summary>
    public static string SlideshowJson(string? existingJson, string urlsText, int refreshSeconds)
    {
        var urls = urlsText.Split('\n').Select(u => u.Trim()).Where(u => u.Length > 0).ToList();
        foreach (var url in urls)
            if (!(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
                throw new ArgumentException($"\"{url}\" is not an http(s) address.");
        if (refreshSeconds < 1) throw new ArgumentException("Refresh must be at least 1 second.");
        var config = SlideshowConfig.FromJson(existingJson ?? "") ?? SlideshowConfig.CreateDefault();
        if (config.Panels.Count == 0) config.Panels.Add(new SlideshowPanelConfig());
        config.Panels[0].Urls = urls;
        config.Panels[0].RefreshIntervalSeconds = refreshSeconds;
        return config.ToJson();
    }
    public static (string Urls, int Refresh) SlideshowFields(string? json)
    {
        var config = SlideshowConfig.FromJson(json ?? "");
        var first = config?.Panels.FirstOrDefault();
        return (string.Join("\n", first?.Urls ?? []), first?.RefreshIntervalSeconds ?? 30);
    }

    /// <summary>Folder Path targets: Finder is the Windows "Explorer" target, Terminal stores as "PowerShell".</summary>
    public static string? FolderTargets(bool finder, bool terminal, string? original)
    {
        var parsed = FolderOpenTargetsHelper.Parse(original);
        var shells = parsed.Where(t => t != FolderOpenTargetsHelper.Explorer).ToList();
        if (terminal && shells.Count == 0) shells.Add(FolderOpenTargetsHelper.PowerShell);
        if (!terminal) shells.Clear();
        var targets = new List<string>();
        if (finder || shells.Count == 0) targets.Add(FolderOpenTargetsHelper.Explorer);
        targets.AddRange(shells);
        var normalized = FolderOpenTargetsHelper.Normalize(targets);
        return normalized == FolderOpenTargetsHelper.Explorer && string.IsNullOrEmpty(original) ? null : normalized;
    }
    public static (bool Finder, bool Terminal) FolderTargetFlags(string? stored)
    {
        var parsed = FolderOpenTargetsHelper.Parse(stored);
        return (parsed.Count == 0 || parsed.Contains(FolderOpenTargetsHelper.Explorer),
            parsed.Any(t => t != FolderOpenTargetsHelper.Explorer));
    }

    public static DateTime? ParseLocalDue(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            throw new ArgumentException("Write the due time as YYYY-MM-DD HH:mm.");
        return DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
    }
    public static string FormatLocalDue(DateTime? utc) =>
        utc is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";

    public static int ParsePositive(string? text, string what, int? max = null)
    {
        if (!int.TryParse(text?.Trim(), out var value) || value < 1 || value > (max ?? int.MaxValue))
            throw new ArgumentException(max is { } m ? $"{what} must be between 1 and {m}." : $"{what} must be a positive number.");
        return value;
    }
}
