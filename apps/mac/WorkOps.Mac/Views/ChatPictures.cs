using Avalonia.Media.Imaging;
using WinWork.Core.FileSharing;

namespace WorkOps.Mac.Views;

/// <summary>Small versions of pictures for the chat, made in the background from files on this disk. Used from the UI thread.</summary>
internal static class ChatPictures
{
    private static readonly Dictionary<string, (DateTime Changed, long Size, (Bitmap, ChatPicture)? Picture)> Kept = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim Two = new(2); // Many large photos at once would take a lot of memory.

    /// <summary>The picture, not turned yet, and what its file says about it; null when it is gone, too large, or can't be drawn.</summary>
    public static async Task<(Bitmap Bitmap, ChatPicture Look)?> LoadAsync(string path)
    {
        var known = Kept.TryGetValue(path, out var kept); await Two.WaitAsync();
        try
        {
            var (changed, size, picture) = await Task.Run(() =>
            {
                var file = new FileInfo(path);
                if (!file.Exists) return default;
                return known && kept.Changed == file.LastWriteTimeUtc && kept.Size == file.Length ? kept : (file.LastWriteTimeUtc, file.Length, Make(path));
            });
            if (Kept.Count >= 60) Kept.Clear(); // Not disposed: a message may still show one.
            Kept[path] = (changed, size, picture);
            return picture;
        }
        // Whatever is wrong with a file, the message still shows its name and buttons.
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        finally { Two.Release(); }
    }

    private static (Bitmap, ChatPicture)? Make(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ChatPicture.Look(file) is { } look ? (Bitmap.DecodeToWidth(file, look.DecodeWidth, BitmapInterpolationMode.MediumQuality), look) : null;
    }
}
