using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace WinWork.Core.PeerSync;

// Deliberately bounded DNS-SD subset: PTR -> SRV -> IPv4 A. TXT is descriptive only;
// identity/fingerprint always come from the HTTPS hello, never from multicast metadata.
internal static class PeerMdnsProtocol
{
    internal const string Service = "_workops._tcp.local";
    internal sealed record Record(string Name, ushort Type, uint Ttl, string? Target, int Port, IPAddress? Address);
    internal sealed record Packet(ushort Id, bool IsResponse, bool WantsUnicast,
        IReadOnlyList<string> Questions, IReadOnlyList<Record> Records);

    internal static byte[] Query()
    {
        using var stream = new MemoryStream();
        Header(stream, 0, 0, 1, 0);
        Name(stream, Service);
        U16(stream, 12); U16(stream, 1);
        return stream.ToArray();
    }

    internal static byte[] Announcement(string instanceLabel, string hostLabel, int port,
        IReadOnlyList<IPAddress> addresses, uint ttl = 120, ushort id = 0)
    {
        using var stream = new MemoryStream();
        Header(stream, id, 0x8400, 0, (ushort)(3 + addresses.Count));
        var instance = $"{instanceLabel}.{Service}";
        var host = $"{hostLabel}.local";
        Resource(stream, Service, 12, 1, ttl, s => Name(s, instance));
        Resource(stream, instance, 33, 0x8001, ttl, s =>
        {
            U16(s, 0); U16(s, 0); U16(s, (ushort)port); Name(s, host);
        });
        Resource(stream, instance, 16, 0x8001, ttl, s => s.WriteByte(0));
        foreach (var address in addresses)
            Resource(stream, host, 1, 0x8001, ttl, s => s.Write(address.GetAddressBytes()));
        return stream.ToArray();
    }

    internal static Packet? Parse(byte[] data)
    {
        if (data.Length is < 12 or > 9000) return null;
        try
        {
            var offset = 0;
            var id = Read16(data, ref offset);
            var flags = Read16(data, ref offset);
            if ((flags & 0x780f) != 0 || (flags & 0x0200) != 0) return null; // opcode, rcode, truncation
            var questions = Read16(data, ref offset);
            var records = Read16(data, ref offset) + Read16(data, ref offset) + Read16(data, ref offset);
            if (questions > 64 || records > 256) return null;
            var names = new List<string>();
            var unicast = false;
            for (var i = 0; i < questions; i++)
            {
                var name = ReadName(data, ref offset);
                var type = Read16(data, ref offset);
                var cls = Read16(data, ref offset);
                if ((cls & 0x7fff) == 1 && type is 1 or 12 or 16 or 33 or 255)
                {
                    names.Add(name);
                    unicast |= (cls & 0x8000) != 0;
                }
            }
            var result = new List<Record>();
            for (var i = 0; i < records; i++)
            {
                var name = ReadName(data, ref offset);
                var type = Read16(data, ref offset);
                var cls = Read16(data, ref offset);
                var ttl = Read32(data, ref offset);
                var length = Read16(data, ref offset);
                var end = checked(offset + length);
                if (end > data.Length) return null;
                string? target = null;
                var port = 0;
                IPAddress? address = null;
                if ((cls & 0x7fff) == 1)
                {
                    if (type == 12) target = ReadName(data, ref offset);
                    else if (type == 33)
                    {
                        if (length < 7) return null;
                        _ = Read16(data, ref offset); _ = Read16(data, ref offset);
                        port = Read16(data, ref offset);
                        target = ReadName(data, ref offset);
                    }
                    else if (type == 1 && length == 4) address = new IPAddress(data.AsSpan(offset, 4));
                    if (offset > end) return null;
                    if (type is 1 or 12 or 33)
                        result.Add(new(name, type, Math.Min(ttl, 4500), target, port, address));
                }
                offset = end;
            }
            return new(id, (flags & 0x8000) != 0, unicast, names, result);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private static string ReadName(byte[] data, ref int offset)
    {
        var cursor = offset;
        var jumped = false;
        var labels = new List<string>();
        var size = 0;
        for (var steps = 0; steps < 128; steps++)
        {
            if (cursor >= data.Length) throw new InvalidDataException();
            var length = data[cursor++];
            if (length == 0)
            {
                if (!jumped) offset = cursor;
                return string.Join('.', labels);
            }
            if ((length & 0xc0) == 0xc0)
            {
                if (cursor >= data.Length) throw new InvalidDataException();
                var pointer = ((length & 0x3f) << 8) | data[cursor++];
                // DNS compression pointers must refer backwards, preventing cycles.
                if (pointer >= cursor - 2) throw new InvalidDataException();
                if (!jumped) offset = cursor;
                cursor = pointer;
                jumped = true;
                continue;
            }
            if (length > 63 || cursor + length > data.Length || (size += length + 1) > 255)
                throw new InvalidDataException();
            labels.Add(Encoding.UTF8.GetString(data, cursor, length));
            cursor += length;
        }
        throw new InvalidDataException();
    }

    private static ushort Read16(byte[] data, ref int offset)
    {
        if (offset + 2 > data.Length) throw new InvalidDataException();
        var value = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));
        offset += 2; return value;
    }

    private static uint Read32(byte[] data, ref int offset)
    {
        if (offset + 4 > data.Length) throw new InvalidDataException();
        var value = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));
        offset += 4; return value;
    }

    private static void Header(Stream stream, ushort id, ushort flags, ushort questions, ushort answers)
    {
        U16(stream, id); U16(stream, flags); U16(stream, questions);
        U16(stream, answers); U16(stream, 0); U16(stream, 0);
    }

    private static void Name(Stream stream, string name)
    {
        foreach (var label in name.Split('.'))
        {
            var bytes = Encoding.UTF8.GetBytes(label);
            if (bytes.Length is 0 or > 63) throw new ArgumentException("Invalid DNS label.");
            stream.WriteByte((byte)bytes.Length); stream.Write(bytes);
        }
        stream.WriteByte(0);
    }

    private static void U16(Stream stream, ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value); stream.Write(bytes);
    }

    private static void Resource(Stream stream, string name, ushort type, ushort cls, uint ttl, Action<Stream> write)
    {
        Name(stream, name); U16(stream, type); U16(stream, cls);
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, ttl); stream.Write(bytes);
        using var payload = new MemoryStream();
        write(payload);
        U16(stream, checked((ushort)payload.Length));
        payload.Position = 0; payload.CopyTo(stream);
    }
}
