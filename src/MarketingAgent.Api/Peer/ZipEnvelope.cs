using System.Buffers.Binary;

namespace MarketingAgent.Api.Peer;

internal static class ZipEnvelope
{
    public static void Check(Stream input)
    {
        if (!input.CanSeek || input.Length < 22 || input.Length > SellReadyImport.UploadLimit)
            throw new RequestProblem("ZIP must be bounded and seekable.");

        byte[] end = Read(input, input.Length - 22, 22);
        int count = U16(end, 10);
        long central = U32(end, 16);
        if (U32(end, 0) != 0x06054b50 || U16(end, 4) != 0 || U16(end, 6) != 0 ||
            U16(end, 8) != count || count is < 1 or > 1000 || U16(end, 20) != 0 ||
            central + U32(end, 12) != input.Length - 22)
            throw new RequestProblem("Unsupported or malformed ZIP directory.");

        long cursor = central;
        var ranges = new List<(long Start, long End)>();
        for (int i = 0; i < count; i++)
        {
            byte[] record = Read(input, cursor, 46);
            int flags = U16(record, 8), method = U16(record, 10);
            int nameLength = U16(record, 28);
            long localOffset = U32(record, 42);
            long compressed = U32(record, 20);
            if (U32(record, 0) != 0x02014b50 || (flags & ~0x080e) != 0 ||
                method is not (0 or 8) || U16(record, 34) != 0 ||
                nameLength is < 1 or > 256 || localOffset >= central)
                throw new RequestProblem("Unsupported ZIP entry flags or method.");
            byte[] name = Read(input, cursor + 46, nameLength);
            cursor += 46 + nameLength + U16(record, 30) + U16(record, 32);

            byte[] local = Read(input, localOffset, 30);
            if (U32(local, 0) != 0x04034b50 || U16(local, 6) != flags ||
                U16(local, 8) != method || U16(local, 26) != nameLength ||
                !name.AsSpan().SequenceEqual(Read(input, localOffset + 30, nameLength)))
                throw new RequestProblem("ZIP local header differs from its directory.");
            long endOfEntry = localOffset + 30 + nameLength + U16(local, 28) + compressed;
            if (endOfEntry > central)
                throw new RequestProblem("ZIP entry extends beyond its data region.");
            if ((flags & 8) != 0)
            {
                byte[] descriptor = Read(input, endOfEntry, 12);
                if (U32(descriptor, 0) == 0x08074b50)
                {
                    endOfEntry += 4;
                    descriptor = Read(input, endOfEntry, 12);
                }
                if (!descriptor.AsSpan().SequenceEqual(record.AsSpan(16, 12)))
                    throw new RequestProblem("ZIP data descriptor does not match its directory.");
                endOfEntry += 12;
            }
            else if (!local.AsSpan(14, 12).SequenceEqual(record.AsSpan(16, 12)))
                throw new RequestProblem("ZIP sizes or CRC differ across headers.");
            ranges.Add((localOffset, endOfEntry));
        }
        long position = 0;
        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            if (range.Start != position)
                throw new RequestProblem("Unexpected or overlapping ZIP local entries.");
            position = range.End;
        }
        if (position != central || cursor != input.Length - 22)
            throw new RequestProblem("Unexpected data between ZIP records.");
        input.Position = 0;
    }

    private static byte[] Read(Stream input, long offset, int length)
    {
        if (offset < 0 || offset > input.Length - length)
            throw new RequestProblem("ZIP record exceeds the archive.");
        var data = new byte[length];
        input.Position = offset;
        input.ReadExactly(data);
        return data;
    }

    private static ushort U16(byte[] value, int position) => BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(position));
    private static uint U32(byte[] value, int position) => BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(position));
}
