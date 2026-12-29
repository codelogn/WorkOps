using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinWork.Core.FileSharing;

namespace WinWork.UI.Views;

/// <summary>Small versions of pictures for the chat, made in the background from files on this disk. Used from the UI thread.</summary>
internal static class ChatPictures
{
    private static readonly Dictionary<string, (DateTime Changed, long Size, (ImageSource, ChatPicture)? Picture)> Kept = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Two = new(2); // Many large photos at once would take a lot of memory.

    /// <summary>The picture, not turned yet, and what its file says about it; null when it is gone, too large, or can't be drawn.</summary>
    public static async Task<(ImageSource Source, ChatPicture Look)?> LoadAsync(string path)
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
            if (Kept.Count >= 60) Kept.Clear();
            Kept[path] = (changed, size, picture);
            return picture;
        }
        // Whatever is wrong with a file, the message still shows its name and buttons.
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        finally { Two.Release(); }
    }

    private static (ImageSource, ChatPicture)? Make(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (ChatPicture.Look(file) is not { } look) return null;
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; image.DecodePixelWidth = look.DecodeWidth; image.StreamSource = file; image.EndInit();
        image.Freeze();
        return (image, look);
    }
}
