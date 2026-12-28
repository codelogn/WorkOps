using System.Security;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace WorkOps.Mac.Platform;

/// <summary>
/// "Start WorkOps when you log in", as a per-user LaunchAgent in ~/Library/LaunchAgents. This works for the
/// ad-hoc-signed app (SMAppService needs a Developer ID-signed bundle) and needs no permission prompt; macOS 13+
/// lists it under System Settings → General → Login Items, where it can also be switched off. The agent opens
/// WorkOps with <see cref="BackgroundArgument"/>, so it starts quietly in the menu bar and keeps LAN sync running.
/// The setting is the file itself, so it stays on this Mac and never syncs to other devices.
/// </summary>
public sealed class MacLoginItem(string? launchAgentsDirectory = null, string? baseDirectory = null)
{
    public const string Label = "com.codelogn.workops.login";
    public const string BackgroundArgument = "--background";
    public string PlistPath { get; } = Path.Combine(launchAgentsDirectory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"), Label + ".plist");
    private readonly string _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;

    public bool IsEnabled => File.Exists(PlistPath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled) { if (File.Exists(PlistPath)) File.Delete(PlistPath); return; }
        if (IsTemporaryLocation(_baseDirectory))
            throw new InvalidOperationException("WorkOps is running from a disk image or a temporary copy that is gone after a restart. " +
                "Drag WorkOps to Applications, open it from there, then turn this on.");
        Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);
        var temp = PlistPath + ".tmp";
        File.WriteAllText(temp, BuildPlist(ProgramArguments(_baseDirectory)));
        File.Move(temp, PlistPath, overwrite: true);
    }

    /// <summary>
    /// The login item stores where WorkOps was when it was turned on. If that copy is gone (moved, renamed, or a build
    /// folder that was cleaned), macOS starts nothing at login although Settings still shows it as on, so point it at
    /// the copy that is running now. A login item whose copy still exists is left alone. Returns whether it changed.
    /// </summary>
    public bool RepairIfMoved()
    {
        if (!IsEnabled || BundlePath(_baseDirectory) == null || IsTemporaryLocation(_baseDirectory)) return false;
        if (RecordedProgram(File.ReadAllText(PlistPath)) is { } program && (File.Exists(program) || Directory.Exists(program))) return false;
        SetEnabled(true);
        return true;
    }

    /// <summary>The bundle or executable a login item starts, or null when the file can't be read as one.</summary>
    public static string? RecordedProgram(string plist)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(plist),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            var arguments = XDocument.Load(reader).Descendants("key").FirstOrDefault(k => k.Value == "ProgramArguments")
                ?.ElementsAfterSelf().FirstOrDefault()?.Elements("string").Select(e => e.Value).ToArray() ?? [];
            return arguments is ["/usr/bin/open", "-a", var bundle, ..] ? bundle : arguments.FirstOrDefault();
        }
        catch (XmlException) { return null; }
    }

    /// <summary>
    /// The mounted WorkOps disk image (macOS numbers a second one), or the random read-only folder macOS runs a downloaded app from until it is moved
    /// (App Translocation). Neither path exists after a restart.
    /// </summary>
    public static bool IsTemporaryLocation(string baseDirectory) =>
        BundlePath(baseDirectory) is { } bundle &&
        (Regex.IsMatch(bundle, @"^/Volumes/WorkOps( \d+)?/") || bundle.Contains("/AppTranslocation/", StringComparison.Ordinal));

    /// <summary>The .app bundle that holds <paramref name="baseDirectory"/> (…/WorkOps.app/Contents/MacOS/), if any.</summary>
    public static string? BundlePath(string baseDirectory)
    {
        var dir = baseDirectory.TrimEnd('/');
        const string suffix = "/Contents/MacOS";
        if (!dir.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var bundle = dir[..^suffix.Length];
        return bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? bundle : null;
    }

    /// <summary>
    /// Inside a bundle, <c>open -a</c> starts it like Finder does (one instance, the right app identity);
    /// a development build runs its executable directly.
    /// </summary>
    public static IReadOnlyList<string> ProgramArguments(string baseDirectory)
    {
        if (BundlePath(baseDirectory) is { } bundle) return ["/usr/bin/open", "-a", bundle, "--args", BackgroundArgument];
        return [Path.Combine(baseDirectory, "WorkOps.Mac"), BackgroundArgument];
    }

    public static string BuildPlist(IReadOnlyList<string> arguments)
    {
        var args = string.Concat(arguments.Select(a => $"\n    <string>{SecurityElement.Escape(a)}</string>"));
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>Label</key><string>{Label}</string>
              <key>ProgramArguments</key><array>{args}
              </array>
              <key>RunAtLoad</key><true/>
              <key>LimitLoadToSessionType</key><string>Aqua</string>
              <key>ProcessType</key><string>Interactive</string>
            </dict></plist>

            """;
    }

    public static bool IsBackgroundLaunch(IEnumerable<string>? args) =>
        args?.Any(a => string.Equals(a, BackgroundArgument, StringComparison.Ordinal)) == true;
}
