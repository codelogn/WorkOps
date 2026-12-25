using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace WinWork.Core.PeerSync;

/// <summary>
/// LAN sync troubleshooting log, off by default. When troubleshooting mode is on, discovery, pairing, the
/// LAN host and sync write plain lines here (kept in memory and in a small file) so the user can copy them
/// into a support conversation. Lines never carry API keys, passwords or request bodies: callers log only
/// addresses, steps and error types, and every line is redacted again before it is kept.
/// </summary>
public static class PeerSyncLog
{
    public const string SettingKey = "PeerSync.Troubleshooting";
    internal const int MaxLines = 3000;
    internal const long MaxFileBytes = 1024 * 1024;
    private static readonly object Sync = new();
    private static readonly LinkedList<string> Buffer = new();
    private static readonly HashSet<string> Secrets = new(StringComparer.Ordinal);
    private static volatile bool _enabled;

    /// <summary>Raised after a line is kept (on the writer's thread).</summary>
    public static event Action<string>? Written;

    public static bool Enabled => _enabled;

    /// <summary>The log file, or null to keep lines in memory only.</summary>
    public static string? FilePath { get; private set; }

    /// <summary>Where the log file goes by default: beside this device's LAN sync certificate.</summary>
    public static string DefaultFilePath()
    {
        try { return Path.Combine(PeerLocalPaths.GetDefaultDirectory(), "lan-sync.log"); }
        catch (IOException) { return Path.Combine(Path.GetTempPath(), "WorkOps-lan-sync.log"); }
    }

    /// <summary>Turns troubleshooting mode on or off for this run. Turning it on writes a header line.</summary>
    public static void Configure(bool enabled, string? filePath = null)
    {
        lock (Sync) { FilePath = filePath; _enabled = enabled; }
        Interlocked.Exchange(ref _localNetworkHintShown, 0);
        if (enabled)
            Write("log", $"Troubleshooting mode on. {Environment.OSVersion} · {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}" +
                $" · {System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version} · {Environment.ProcessPath}" +
                (OperatingSystem.IsMacOS() ? $" · executable UUID {ExecutableUuid(Environment.ProcessPath) ?? "unknown"}" : ""));
    }

    /// <summary>The Mach-O UUID of a macOS executable, which Local Network privacy identifies apps by.</summary>
    internal static string? ExecutableUuid(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var head = new byte[(int)Math.Min(stream.Length, 64 * 1024)];
            stream.ReadExactly(head);
            return ReadMachOUuid(head);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Reads LC_UUID from a 64-bit little-endian Mach-O image, or from the first slice of a universal one.
    /// Returns null for anything else or when the load commands are cut short.
    /// </summary>
    internal static string? ReadMachOUuid(ReadOnlySpan<byte> image)
    {
        const uint Fat = 0xcafebabe, Thin64 = 0xfeedfacf, LcUuid = 0x1b;
        if (image.Length < 32) return null;
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(image) == Fat)
        {
            if (image.Length < 8 + 20) return null;
            var offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(image[16..]);
            return offset >= (uint)image.Length ? null : ReadMachOUuid(image[(int)offset..]);
        }
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(image) != Thin64) return null;
        var commands = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(image[16..]);
        var at = 32;
        for (var i = 0; i < commands; i++)
        {
            if (at + 8 > image.Length) return null;
            var cmd = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(image[at..]);
            var size = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(image[(at + 4)..]);
            if (size < 8) return null;
            if (cmd == LcUuid)
                return at + 24 > image.Length ? null : Convert.ToHexString(image.Slice(at + 8, 16));
            at += size;
        }
        return null;
    }

    /// <summary>Marks a value (an API key) that must never appear in the log, even inside an error message.</summary>
    public static void AddSecret(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length < 6) return;
        lock (Sync) { if (Secrets.Count < 64) Secrets.Add(secret); }
    }

    public static void Write(string area, string message)
    {
        if (!_enabled) return;
        var line = Format(DateTimeOffset.Now, area, message);
        lock (Sync)
        {
            foreach (var secret in Secrets) line = line.Replace(secret, "[redacted]", StringComparison.Ordinal);
            Buffer.AddLast(line);
            while (Buffer.Count > MaxLines) Buffer.RemoveFirst();
            AppendToFile(line);
        }
        try { Written?.Invoke(line); } catch { /* a listener must never break sync */ }
    }

    /// <summary>Logs an exception's type chain and socket error codes, which say most about network failures.</summary>
    public static void Error(string area, string what, Exception ex) => Error(area, what, ex, OperatingSystem.IsMacOS());

    internal static void Error(string area, string what, Exception ex, bool isMacOS)
    {
        Write(area, $"{what} failed: {Describe(ex)}");
        if (_enabled && IsLocalNetworkBlock(ex, isMacOS) && Interlocked.Exchange(ref _localNetworkHintShown, 1) == 0)
            Write("hint", LocalNetworkHint);
    }

    /// <summary>
    /// Written once per run, after the first failure that looks like macOS Local Network privacy: the system
    /// answers "No route to host" for every LAN address (even this Mac's own) while Terminal reaches them fine.
    /// </summary>
    internal const string LocalNetworkHint =
        "macOS answered \"No route to host\". If the other device answers from Terminal (nc -vz <address> 47820), " +
        "macOS is blocking WorkOps from the local network: open System Settings > Privacy & Security > Local Network, " +
        "turn WorkOps on (or off and on), then quit and reopen WorkOps. If WorkOps is not listed, macOS is matching it " +
        "to another app by its executable's UUID (dwarfdump --uuid); rebuild with scripts/mac/build-app.sh, which gives it its own.";

    private static int _localNetworkHintShown;

    /// <summary>True when an error is the "No route to host" that macOS Local Network privacy returns.</summary>
    internal static bool IsLocalNetworkBlock(Exception ex, bool isMacOS)
    {
        if (!isMacOS) return false;
        for (var e = ex; e != null; e = e.InnerException)
            if (e is SocketException { SocketErrorCode: SocketError.HostUnreachable }) return true;
        return false;
    }

    public static IReadOnlyList<string> Lines() { lock (Sync) return Buffer.ToArray(); }

    /// <summary>The whole log as text to paste, newest last.</summary>
    public static string Text()
    {
        var lines = Lines();
        return lines.Count == 0
            ? "The LAN sync log is empty. Turn on troubleshooting mode, then try Find, Check address or Pair again."
            : string.Join(Environment.NewLine, lines);
    }

    public static void Clear()
    {
        lock (Sync)
        {
            Buffer.Clear();
            Interlocked.Exchange(ref _localNetworkHintShown, 0);
            try { if (FilePath != null && File.Exists(FilePath)) File.Delete(FilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static string Format(DateTimeOffset at, string area, string message)
    {
        var text = Redact(message ?? "").Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        if (text.Length > 600) text = text[..600] + "…";
        return $"{at:yyyy-MM-dd HH:mm:ss.fff zzz} [{area}] {text}";
    }

    private static readonly Regex KeyValue = new(
        @"(?i)\b(x-workops-api-key|api[_-]?key|apikey|password|passwd|pwd|secret|token|authorization)(\s*[:=]\s*|""\s*:\s*"")(bearer\s+|basic\s+)?[^\s,;""&]+",
        RegexOptions.Compiled);

    /// <summary>Removes anything shaped like a credential: name=value or name: value pairs for keys, passwords and tokens.</summary>
    internal static string Redact(string text) => KeyValue.Replace(text, m => m.Groups[1].Value + m.Groups[2].Value + "[redacted]");

    internal static string Describe(Exception ex)
    {
        var parts = new List<string>();
        for (var e = ex; e != null && parts.Count < 5; e = e.InnerException)
        {
            var part = e.GetType().Name;
            if (e is SocketException s) part += $"({s.SocketErrorCode}, {s.ErrorCode})";
            if (e is HttpRequestException { StatusCode: { } code }) part += $"(HTTP {(int)code} {code})";
            if (!string.IsNullOrWhiteSpace(e.Message)) part += ": " + e.Message;
            parts.Add(part);
        }
        return string.Join(" <- ", parts);
    }

    private static void AppendToFile(string line)
    {
        if (FilePath == null) return;
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var file = new FileInfo(FilePath);
            if (file.Exists && file.Length > MaxFileBytes)
                File.Move(FilePath, FilePath + ".old", overwrite: true);
            File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
