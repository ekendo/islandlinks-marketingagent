using System.Buffers.Binary;

namespace MarketingAgent.Api.Peer;

internal static class ImageBounds
{
    public static (int Width, int Height) Read(ReadOnlySpan<byte> bytes, string mime)
    {
        var (width, height) = mime == "image/png" ? Png(bytes) : Jpeg(bytes);
        if (width is < 1 or > 8000 || height is < 1 or > 8000 || (long)width * height > 32_000_000)
            throw new RequestProblem("Image dimensions exceed the limit.");
        return (width, height);
    }

    private static (int, int) Png(ReadOnlySpan<byte> data)
    {
        if (data.Length < 45 || !data[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new RequestProblem("Invalid PNG signature.");
        int offset = 8, width = 0, height = 0;
        bool image = false;
        while (offset <= data.Length - 12)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(data[offset..]);
            if (length < 0 || length > data.Length - offset - 12)
                throw new RequestProblem("Invalid PNG chunk length.");
            var type = data.Slice(offset + 4, 4);
            var content = data.Slice(offset + 8, length);
            uint expected = BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 8 + length)..]);
            uint crc = uint.MaxValue;
            foreach (byte b in data.Slice(offset + 4, length + 4))
            {
                crc ^= b;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320U : 0);
            }
            if (~crc != expected)
                throw new RequestProblem("PNG checksum mismatch.");
            if (offset == 8)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13)
                    throw new RequestProblem("PNG requires a valid IHDR.");
                width = BinaryPrimitives.ReadInt32BigEndian(content);
                height = BinaryPrimitives.ReadInt32BigEndian(content[4..]);
            }
            else if (type.SequenceEqual("IEND"u8) && length == 0 && image && offset + 12 == data.Length)
                return (width, height);
            else if (type.SequenceEqual("IDAT"u8))
                image = true;
            else if (!type.SequenceEqual("PLTE"u8) && !type.SequenceEqual("tRNS"u8) &&
                !type.SequenceEqual("sRGB"u8) && !type.SequenceEqual("gAMA"u8) &&
                !type.SequenceEqual("cHRM"u8) && !type.SequenceEqual("pHYs"u8))
                throw new RequestProblem("PNG includes unsupported metadata.");
            offset += length + 12;
        }
        throw new RequestProblem("Incomplete PNG image.");
    }

    private static (int, int) Jpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || data[0] != 0xff || data[1] != 0xd8 || data[^2] != 0xff || data[^1] != 0xd9)
            throw new RequestProblem("Invalid JPEG signature.");
        int offset = 2, width = 0, height = 0;
        while (offset <= data.Length - 4)
        {
            if (data[offset++] != 0xff)
                break;
            byte marker = data[offset++];
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            if (length < 2 || length > data.Length - offset)
                break;
            var payload = data.Slice(offset + 2, length - 2);
            if (marker == 0xc0 && payload.Length >= 6)
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(payload[1..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(payload[3..]);
            }
            else if (marker == 0xda && width > 0 && height > 0)
            {
                for (int i = offset + length; i < data.Length - 2; i++)
                {
                    if (data[i] != 0xff)
                        continue;
                    byte next = data[++i];
                    if (next != 0 && next is not (>= 0xd0 and <= 0xd7))
                        throw new RequestProblem("JPEG contains an unsupported marker or trailing data.");
                }
                return (width, height);
            }
            else if (marker == 0xe0 && !payload.StartsWith("JFIF\0"u8) ||
                marker == 0xe2 && !payload.StartsWith("ICC_PROFILE\0"u8) ||
                marker is >= 0xe1 and <= 0xef and not 0xe2 || marker == 0xfe)
                throw new RequestProblem("JPEG includes unsupported metadata.");
            offset += length;
        }
        throw new RequestProblem("JPEG is not a complete baseline listing image.");
    }
}
