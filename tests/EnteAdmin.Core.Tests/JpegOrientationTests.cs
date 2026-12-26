using EnteAdmin.Core.Photos;

namespace EnteAdmin.Core.Tests;

public class JpegOrientationTests
{
    private static byte[] Jpeg(bool isLittleEndian, byte orientation)
    {
        byte[] Number(int value, int size)
        {
            var bytes = new byte[size];
            for (var index = 0; index < size; index++)
            {
                bytes[isLittleEndian ? index : size - 1 - index] = (byte)(value >> (8 * index));
            }

            return bytes;
        }

        byte[] tiff =
        [
            .. isLittleEndian ? "II"u8 : "MM"u8, .. Number(42, 2), .. Number(8, 4), .. Number(2, 2),
            .. Number(0x010F, 2), .. Number(2, 2), .. Number(1, 4), .. Number(0, 4),
            .. Number(0x0112, 2), .. Number(3, 2), .. Number(1, 4), .. Number(orientation, 2), 0, 0,
        ];
        byte[] exif = [.. "Exif\0\0"u8, .. tiff];
        return [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, 0xFF, 0xDA, 0, 2, 9, 9];
    }

    [Theory]
    [InlineData(true, 6, 6)]
    [InlineData(false, 6, 6)]
    [InlineData(true, 8, 8)]
    [InlineData(false, 3, 3)]
    [InlineData(true, 0, 1)]
    [InlineData(true, 9, 1)]
    public void Reads_the_camera_position(bool isLittleEndian, byte orientation, int expected) =>
        Assert.Equal(expected, JpegOrientation.Read(Jpeg(isLittleEndian, orientation)));

    [Fact]
    public void A_cut_or_corrupt_file_never_fails()
    {
        var whole = Jpeg(true, 6);
        for (var length = 0; length < whole.Length; length++)
        {
            Assert.InRange(JpegOrientation.Read(whole.AsSpan(0, length)), 1, 8);
        }

        for (var index = 0; index < whole.Length; index++)
        {
            var corrupt = (byte[])whole.Clone();
            corrupt[index] = 0xFF;
            Assert.InRange(JpegOrientation.Read(corrupt), 1, 8);
        }
    }
}
