using System.Buffers.Binary;
using System.IO.Compression;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// Real PNG files made by hand (8-bit grey, no library), so that a test of image handling does not depend on the library under test.
/// All data is generated; nothing is copied.
/// </summary>
public static class TestImages
{
    /// <summary>An image of one grey, which compresses to a few kilobytes however many pixels it has.</summary>
    public static byte[] Flat(int width, int height) => Build(width, height, row => Array.Fill(row, (byte)0x80));

    /// <summary>An image of noise, which hardly compresses: about <paramref name="width"/> x <paramref name="height"/> bytes.</summary>
    public static byte[] Noise(int width, int height) => Build(width, height, row => System.Security.Cryptography.RandomNumberGenerator.Fill(row));

    /// <summary>
    /// Black and white noise at one bit per pixel: the smallest file for its pixels, which grows when written again at 8 bits.
    /// </summary>
    public static byte[] BitNoise(int width, int height) => Build(width, height, row => System.Security.Cryptography.RandomNumberGenerator.Fill(row), bitDepth: 1, CompressionLevel.SmallestSize);

    private static byte[] Build(int width, int height, Action<byte[]> fillRow, byte bitDepth = 8, CompressionLevel level = CompressionLevel.Fastest)
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = bitDepth;
        header[9] = 0; // grey
        Chunk(png, "IHDR", header);

        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, level, leaveOpen: true))
        {
            var row = new byte[((width * bitDepth) + 7) / 8];
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0); // filter: none
                fillRow(row);
                zlib.Write(row);
            }
        }

        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream output, string type, byte[] content)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, content.Length);
        output.Write(length);
        var typed = new byte[4 + content.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        content.CopyTo(typed, 4);
        output.Write(typed);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typed));
        output.Write(crc);
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
