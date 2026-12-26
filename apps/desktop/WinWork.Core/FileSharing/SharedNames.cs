using System.Text;

namespace WinWork.Core.FileSharing;

/// <summary>
/// File names that travel between Windows and Mac. Names and relative paths always arrive from another device, so
/// everything that turns one into a path on this disk goes through here: it can never leave its folder, never lands
/// on an existing file, and is always legal on both systems. Relative paths use '/'.
/// </summary>
public static class SharedNames
{
    /// <summary>WorkOps's own hidden folder inside a shared or receiving folder. Never copied, never accepted.</summary>
    public const string PrivateFolder = ".workops";
    private const int MaxNameBytes = 240; // APFS and ext4 allow 255 UTF-8 bytes, NTFS 255 characters; leave room for " (2)".
    private const int MaxPathLength = 1000;
    private const int MaxDepth = 40;
    private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³"
    };
    private static readonly HashSet<string> Junk = new(StringComparer.OrdinalIgnoreCase)
    { ".DS_Store", "Thumbs.db", "ehthumbs.db", "desktop.ini", "autorun.inf", ".localized", "Icon\r" };

    /// <summary>One file or folder name made legal on both systems. "a:b?.txt" becomes "a_b_.txt".</summary>
    public static string Clean(string? name)
    {
        var text = Compose(name ?? "");
        var clean = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            // Direction overrides can make "gpj.exe" read as "exe.jpg".
            if (c is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')) continue;
            clean.Append(char.IsControl(c) || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : c);
        }
        var result = Shorten(clean.ToString().TrimEnd('.', ' '));
        if (result.Trim().Length == 0 || result.Trim('.').Length == 0) return "file";
        var stem = result.Split('.')[0].TrimEnd(' ');
        return Devices.Contains(stem) || result.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
            result.Equals("autorun.inf", StringComparison.OrdinalIgnoreCase) || IsPrivate(result) ? "_" + result : result;
    }

    /// <summary>A relative path made legal on both systems, segment by segment. ".." and empty parts are dropped.</summary>
    public static string CleanPath(string? relative)
    {
        var parts = (relative ?? "").Split('/').Where(p => p.Length > 0 && p != "." && p != "..").Select(Clean).ToArray();
        if (parts.Length == 0) return "file";
        if (parts.Length > MaxDepth) throw new IOException("This file is in too many folders to copy.");
        var path = string.Join('/', parts);
        return path.Length > MaxPathLength ? throw new IOException("This file's path is too long to copy.") : path;
    }

    /// <summary>Whether a relative path can exist unchanged on both systems.</summary>
    public static bool IsPortable(string? relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Length > MaxPathLength) return false;
        var parts = relative.Split('/');
        return parts.Length <= MaxDepth && parts.All(p => p.Length > 0 && p != "." && p != ".." && Clean(p) == p);
    }

    /// <summary>Files the system makes for itself, and half-written ones: never worth copying.</summary>
    public static bool IsJunk(string name) => Junk.Contains(name) || IsPrivate(name) ||
        name.StartsWith("~$", StringComparison.Ordinal) || name.StartsWith("._", StringComparison.Ordinal) ||
        name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);

    private static bool IsPrivate(string name) => name.Equals(PrivateFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Macs may store "é" as two characters and Windows as one. One form, so both name the same file.</summary>
    public static string Compose(string text)
    {
        try { return text.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return new string(text.Select(c => char.IsSurrogate(c) ? '_' : c).ToArray()); }
    }

    /// <summary>What two names share when Windows and Macs would treat them as the same file.</summary>
    public static string Key(string relative) => Compose(relative).ToUpperInvariant();

    /// <summary>
    /// The full path of <paramref name="relative"/> under <paramref name="root"/>. Throws when it would leave the folder,
    /// also through a link inside it.
    /// </summary>
    public static string Inside(string root, string relative)
    {
        if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("The folder must be a full path.", nameof(root));
        if (!IsPortable(relative)) throw new IOException("This file name can't be used here.");
        var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        foreach (var part in relative.Split('/'))
        {
            current = Path.Combine(current, part);
            // Cloud folders are reparse points too; only a real link points somewhere else.
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget != null) throw new IOException($"“{part}” is a link to another place, so WorkOps left it alone.");
        }
        return current;
    }

    /// <summary>"report.pdf", or "report (2).pdf" when that name is taken by a file or folder.</summary>
    public static string Free(string folder, string name)
    {
        var taken = Path.Combine(folder, name);
        if (!Exists(taken)) return taken;
        // "archive.tar.gz" reads better as "archive.tar (2).gz" than not finding the extension at all.
        var extension = Path.GetExtension(name);
        var stem = extension.Length == name.Length ? name : name[..^extension.Length];
        if (extension.Length == name.Length) extension = "";
        for (var i = 2; i < 10000; i++)
        {
            var next = Path.Combine(folder, $"{stem} ({i}){extension}");
            if (!Exists(next)) return next;
        }
        return Path.Combine(folder, $"{stem} ({Guid.NewGuid():N}){extension}");
    }

    /// <summary>True for anything at this path, a broken link included.</summary>
    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget != null;

    private static string Shorten(string name)
    {
        if (Encoding.UTF8.GetByteCount(name) <= MaxNameBytes) return name;
        var extension = Path.GetExtension(name);
        if (Encoding.UTF8.GetByteCount(extension) > 20) extension = "";
        var room = MaxNameBytes - Encoding.UTF8.GetByteCount(extension);
        var stem = new StringBuilder();
        foreach (var rune in name[..^extension.Length].EnumerateRunes())
        {
            if ((room -= rune.Utf8SequenceLength) < 0) break;
            stem.Append(rune);
        }
        return stem.ToString().TrimEnd(' ', '.') + extension;
    }
}
