using System.Buffers.Binary;

namespace UPlant.Mobile;

internal static class Dymo640PrintJob
{
    public const int HeadDots = 128;
    public const int MaxColumns = 3150;
    private const int BytesPerColumn = HeadDots / 8;
    private const int BlockSize = 500;
    private const byte Escape = 0x1B;
    private const ushort FrameMarker = 0x1234;

    public static IEnumerable<byte[]> Encode(int columns, byte[] raster, int copies = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(copies, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(copies, 20);
        if (columns is < 150 or > MaxColumns || raster.Length != columns * BytesPerColumn)
        {
            throw new ArgumentException($"Expected 150–{MaxColumns} columns of 128 monochrome dots.", nameof(raster));
        }

        // The printer's command dimensions and frame length are little-endian.
        byte[] rasterCommand = [Escape, (byte)'D', 0x81, 2, 0, 0, 0, 0, HeadDots, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(rasterCommand.AsSpan(4, 4), columns);
        byte[] body =
        [
            Escape, (byte)'s', 0x9A, 0x02, 0, 0,
            Escape, (byte)'#', (byte)copies,
            .. rasterCommand, .. raster,
            Escape, (byte)'p', (byte)'0',
            Escape, (byte)'A',
            Escape, (byte)'Q'
        ];

        byte[] header = [0xFF, 0xF0, (byte)(FrameMarker >> 8), (byte)(FrameMarker & 0xFF), 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4, 4), body.Length);
        header[8] = (byte)header.Sum(value => value);
        yield return header;

        for (var offset = 0; offset < body.Length; offset += BlockSize)
        {
            var count = Math.Min(BlockSize, body.Length - offset);
            var last = offset + count == body.Length;
            var packet = new byte[1 + count + (last ? 2 : 0)];
            var block = offset / BlockSize;
            packet[0] = (byte)(block >= Escape ? block + 1 : block); // Skip the reserved escape byte.
            Array.Copy(body, offset, packet, 1, count);
            if (last)
            {
                BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1 + count), FrameMarker);
            }
            yield return packet;
        }
    }
}
