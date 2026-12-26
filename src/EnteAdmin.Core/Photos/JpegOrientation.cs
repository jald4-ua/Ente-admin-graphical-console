using System.Buffers.Binary;

namespace EnteAdmin.Core.Photos;

/// <summary>
/// Lee la marca EXIF con la posición de la cámara. Los móviles guardan las fotos verticales tumbadas y solo lo anotan ahí.
/// Se lee a mano porque WPF no gira la imagen por sí solo.
/// </summary>
public static class JpegOrientation
{
    public const int Normal = 1;

    private const int OrientationTag = 0x0112;
    private const int EntrySize = 12;
    private const byte StartOfImage = 0xD8;
    private const byte StartOfScan = 0xDA;
    private const byte App1 = 0xE1;

    /// <summary>De 1 a 8. Lo que no sea un JPEG con esa marca se considera normal.</summary>
    public static int Read(ReadOnlySpan<byte> image)
    {
        if (image.Length < 4 || image[0] != 0xFF || image[1] != StartOfImage)
        {
            return Normal;
        }

        var rest = image[2..];
        while (rest.Length >= 4 && rest[0] == 0xFF && rest[1] != StartOfScan)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (length < 2 || rest.Length < 2 + length)
            {
                return Normal;
            }

            var segment = rest[4..(2 + length)];
            if (rest[1] == App1 && segment.StartsWith("Exif\0\0"u8))
            {
                return ReadTiff(segment[6..]);
            }

            rest = rest[(2 + length)..];
        }

        return Normal;
    }

    private static int ReadTiff(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8 || !(tiff.StartsWith("II"u8) || tiff.StartsWith("MM"u8)))
        {
            return Normal;
        }

        var isLittleEndian = tiff[0] == 'I';
        var start = isLittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (start > tiff.Length - 2)
        {
            return Normal;
        }

        var directory = tiff[(int)start..];
        var count = Word(directory, isLittleEndian);
        for (var index = 0; index < count && directory.Length >= 2 + ((index + 1) * EntrySize); index++)
        {
            var entry = directory[(2 + (index * EntrySize))..];
            if (Word(entry, isLittleEndian) == OrientationTag)
            {
                var value = Word(entry[8..], isLittleEndian);
                return value is >= 1 and <= 8 ? value : Normal;
            }
        }

        return Normal;
    }

    private static int Word(ReadOnlySpan<byte> data, bool isLittleEndian) =>
        isLittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
}
