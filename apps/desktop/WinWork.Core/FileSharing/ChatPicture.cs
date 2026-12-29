using System.Buffers.Binary;

namespace WinWork.Core.FileSharing;

/// <summary>
/// What the head of a picture file says about it, read before anything is decoded: a small file can claim to be a picture
/// that needs gigabytes of memory, and such a one is not shown in the chat.
/// </summary>
/// <param name="Turn">How a phone held the camera: the EXIF orientation, 1 (upright) to 8.</param>
public sealed record ChatPicture(int Width, int Height, int Turn = 1)
{
    public const long MaxBytes = 60_000_000, MaxPixels = 120_000_000;
    /// <summary>The largest a preview gets in the chat.</summary>
    public const int MostWidth = 320, MostHeight = 240;

    /// <summary>Lying on its side, so width and height change places when it is drawn.</summary>
    public bool OnItsSide => Turn >= 5;
    /// <summary>Mirrored before it is turned.</summary>
    public bool Mirrored => Turn is 2 or 4 or 5 or 7;
    /// <summary>Degrees to turn it clockwise.</summary>
    public int Degrees => Turn switch { 3 or 4 => 180, 5 or 8 => 270, 6 or 7 => 90, _ => 0 };

    /// <summary>The width to decode it at, before turning. Twice as many dots as shown, for sharp screens, and never more than it has.</summary>
    public int DecodeWidth
    {
        get
        {
            var (most, high) = OnItsSide ? (MostHeight, MostWidth) : (MostWidth, MostHeight);
            return Math.Max(1, (int)(Width * Math.Min(1, 2 * Math.Min((double)most / Width, (double)high / Height))));
        }
    }

    /// <summary>The size it is shown at: inside the largest preview, and never enlarged.</summary>
    public (double Width, double Height) Shown
    {
        get
        {
            var (w, h) = OnItsSide ? (Height, Width) : (Width, Height);
            var scale = Math.Min(1, Math.Min((double)MostWidth / w, (double)MostHeight / h));
            return (Math.Max(1, w * scale), Math.Max(1, h * scale));
        }
    }

    /// <summary>Null when it isn't a picture this knows, or is too large to show.</summary>
    public static ChatPicture? Look(Stream file)
    {
        try { return file.Length <= MaxBytes && Read(file) is { Width: > 0, Height: > 0 } found && (long)found.Width * found.Height <= MaxPixels ? found : null; }
        catch (EndOfStreamException) { return null; }
        finally { file.Position = 0; }
    }

    private static ChatPicture? Read(Stream file)
    {
        var head = new byte[30]; file.Position = 0; file.ReadExactly(head, 0, 26);
        if (head.AsSpan(0, 8).SequenceEqual(Png)) return new(Big(head, 16), Big(head, 20));
        if (head.AsSpan(0, 4).SequenceEqual("GIF8"u8)) return new(BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(6)), BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(8)));
        if (head.AsSpan(0, 2).SequenceEqual("BM"u8)) return new(Little(head, 18), Math.Abs(Math.Max(Little(head, 22), -int.MaxValue))); // Below zero: stored top down.
        if (head[0] == 0xFF && head[1] == 0xD8) { file.Position = 2; return Jpeg(file); }
        if (!head.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !head.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return null;
        file.ReadExactly(head, 26, 4);
        return head[15] switch
        {
            (byte)'X' => new(1 + (head[24] | head[25] << 8 | head[26] << 16), 1 + (head[27] | head[28] << 8 | head[29] << 16)),
            (byte)'L' => BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(21)) is var bits ? new(1 + (int)(bits & 0x3FFF), 1 + (int)(bits >> 14 & 0x3FFF)) : null,
            (byte)' ' => new(BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(26)) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(28)) & 0x3FFF),
            _ => null
        };
    }
    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static int Big(byte[] data, int at) => BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(at));
    private static int Little(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));

    /// <summary>Goes from part to part: the camera's notes hold the turn, and the frame holds the size.</summary>
    private static ChatPicture? Jpeg(Stream file)
    {
        var turn = 1; var part = new byte[4];
        for (var parts = 0; parts < 500; parts++)
        {
            file.ReadExactly(part, 0, 4);
            if (part[0] != 0xFF) return null;
            var length = BinaryPrimitives.ReadUInt16BigEndian(part.AsSpan(2)) - 2;
            if (length < 0) return null;
            var next = file.Position + length;
            if (part[1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                var frame = new byte[5]; file.ReadExactly(frame);
                return new(BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(3)), BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(1)), turn);
            }
            if (part[1] == 0xE1 && turn == 1) { var notes = new byte[length]; file.ReadExactly(notes); turn = TurnIn(notes); }
            file.Position = next;
        }
        return null;
    }

    private static int TurnIn(ReadOnlySpan<byte> exif)
    {
        if (exif.Length < 14 || !exif[..6].SequenceEqual("Exif\0\0"u8)) return 1;
        var tiff = exif[6..]; var little = tiff[0] == 'I';
        ushort Short(ReadOnlySpan<byte> at) => little ? BinaryPrimitives.ReadUInt16LittleEndian(at) : BinaryPrimitives.ReadUInt16BigEndian(at);
        var start = little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (start > tiff.Length - 2) return 1;
        var entries = tiff[(int)start..]; var count = Short(entries); entries = entries[2..];
        for (var i = 0; i < count && entries.Length >= 12; i++, entries = entries[12..])
            if (Short(entries) == 0x0112) return Short(entries[8..]) is >= 1 and <= 8 and var turn ? turn : 1;
        return 1;
    }
}
