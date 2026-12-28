using System.Security.Cryptography;
using System.Text.Json;

namespace WinWork.Core.FileSharing;

/// <summary>
/// Files that are still arriving. Each one grows in a private folder, so a break in the connection loses nothing and a
/// half file is never seen under its real name. Only a file whose size and SHA-256 match what was promised leaves it.
/// </summary>
public sealed class PartialFiles(string folder)
{
    /// <summary>Space that stays free on the disk, so an arriving file can't fill it to the last byte.</summary>
    public const long SpareBytes = 200L * 1024 * 1024;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
    private readonly Dictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    internal Func<string, long> FreeSpace = path => new DriveInfo(Path.GetFullPath(path)).AvailableFreeSpace;

    private sealed record Promise(long Size, string Sha256);

    public static bool IsId(string? id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);
    public static bool IsHash(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigitUpper);
    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>How much of this file is already here. Starts over when the promise changed.</summary>
    public async Task<long> BeginAsync(string id, long size, string sha256, CancellationToken ct = default)
    {
        if (!IsId(id) || !IsHash(sha256) || size < 0) throw new ArgumentException("Invalid file details.");
        using var _ = await EnterAsync(id, ct);
        MakeFolder();
        var promise = new Promise(size, sha256);
        if (Read(id) != promise)
        {
            Remove(id);
            await File.WriteAllTextAsync(Meta(id), JsonSerializer.Serialize(promise), ct);
        }
        var have = Length(id);
        if (have > size) { File.Delete(Data(id)); have = 0; }
        long free;
        try { free = FreeSpace(folder); } catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { free = long.MaxValue; }
        if (size - have > free - SpareBytes) { Remove(id); throw new IOException("There isn't enough free disk space for this file."); }
        return have;
    }

    /// <summary>
    /// Adds bytes at <paramref name="offset"/> and returns the new length. When the offset isn't where the file ends,
    /// nothing is written and the real length comes back, so the sender continues from there.
    /// </summary>
    public async Task<long> AppendAsync(string id, long offset, Stream source, Action<long>? progress = null, CancellationToken ct = default)
    {
        if (!IsId(id)) throw new ArgumentException("Invalid file details.");
        using var _ = await EnterAsync(id, ct);
        var promise = Read(id) ?? throw new FileRefusedException("This transfer is over.", gone: true);
        var have = Length(id);
        if (offset != have) return have;
        await using var file = new FileStream(Data(id), FileMode.Append, FileAccess.Write, FileShare.Read, 1 << 16, FileOptions.Asynchronous);
        var buffer = new byte[1 << 18];
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            if (have + read > promise.Size) throw new InvalidDataException("The file is longer than promised.");
            await file.WriteAsync(buffer.AsMemory(0, read), ct);
            have += read;
            progress?.Invoke(have);
        }
        return have;
    }

    /// <summary>Checks the finished file and hands its path to <paramref name="place"/>, which moves it to where it belongs.</summary>
    public async Task<T> FinishAsync<T>(string id, Func<string, T> place, CancellationToken ct = default)
    {
        if (!IsId(id)) throw new ArgumentException("Invalid file details.");
        using var _ = await EnterAsync(id, ct);
        var promise = Read(id) ?? throw new FileRefusedException("This transfer is over.", gone: true);
        if (promise.Size == 0 && !File.Exists(Data(id))) await File.WriteAllBytesAsync(Data(id), [], ct);
        if (Length(id) != promise.Size) throw new InvalidDataException("The file is not complete yet.");
        if (await HashAsync(Data(id), ct) != promise.Sha256)
        {
            Remove(id);
            throw new InvalidDataException("The file arrived damaged and was thrown away. Send it again.");
        }
        var result = place(Data(id));
        Remove(id);
        return result;
    }

    public async Task DropAsync(string id)
    {
        if (!IsId(id)) return;
        using var _ = await EnterAsync(id, default);
        Remove(id);
    }

    /// <summary>Removes halves nobody continued for a week.</summary>
    public void Prune(DateTime nowUtc)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            if (file.Extension is ".half" or ".json" && nowUtc - file.LastWriteTimeUtc > KeepFor)
                try { file.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static async Task<string> HashAsync(string path, CancellationToken ct = default)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
    }

    private string Data(string id) => Path.Combine(folder, id + ".half");
    private string Meta(string id) => Path.Combine(folder, id + ".json");
    private long Length(string id) => new FileInfo(Data(id)) is { Exists: true } info ? info.Length : 0;

    private Promise? Read(string id)
    {
        try { return File.Exists(Meta(id)) ? JsonSerializer.Deserialize<Promise>(File.ReadAllText(Meta(id))) : null; }
        catch (JsonException) { return null; }
    }

    private void Remove(string id)
    {
        if (File.Exists(Data(id))) File.Delete(Data(id));
        if (File.Exists(Meta(id))) File.Delete(Meta(id));
    }

    private void MakeFolder() => PrivateFolders.Create(folder);

    private async Task<IDisposable> EnterAsync(string id, CancellationToken ct)
    {
        SemaphoreSlim gate;
        lock (_gates) if (!_gates.TryGetValue(id, out gate!)) _gates[id] = gate = new(1, 1);
        await gate.WaitAsync(ct);
        return new Exit(gate);
    }

    private sealed class Exit(SemaphoreSlim gate) : IDisposable { public void Dispose() => gate.Release(); }
}

internal static class PrivateFolders
{
    /// <summary>Creates a folder only this person can read, hidden on Windows when its name starts with a dot.</summary>
    public static void Create(string folder)
    {
        if (Directory.Exists(folder)) return;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            for (var info = new DirectoryInfo(folder); info != null; info = info.Parent)
                if (info.Name == SharedNames.PrivateFolder) { info.Attributes |= FileAttributes.Hidden; break; }
        }
        else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Writes a small file so that a crash leaves either the old one or the new one.</summary>
    public static void WriteAll(string path, string text)
    {
        Create(Path.GetDirectoryName(path)!);
        var next = path + ".new";
        File.WriteAllText(next, text);
        File.Move(next, path, overwrite: true);
    }
}
