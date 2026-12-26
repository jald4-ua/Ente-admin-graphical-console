using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EnteAdmin.Core.Photos;

namespace EnteAdmin.App;

/// <summary>Reduce los originales con los códecs que tenga instalados Windows.</summary>
public sealed class PhotoDecoder : IPhotoDecoder
{
    private const int PreviewSize = 1600;
    private const int JpegQuality = 88;

    public byte[]? CreatePreview(byte[] original)
    {
        try
        {
            using var stream = new MemoryStream(original);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            var scale = Math.Min(1.0, (double)PreviewSize / Math.Max(frame.PixelWidth, frame.PixelHeight));
            BitmapSource image = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            image = Upright(image, JpegOrientation.Read(original));

            // Un JPEG no guarda transparencia: sin fondo blanco, las zonas transparentes saldrían negras.
            image = OnWhite(image);
            var encoder = new JpegBitmapEncoder { QualityLevel = JpegQuality };
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var result = new MemoryStream();
            encoder.Save(result);
            return result.ToArray();
        }
        catch (Exception)
        {
            // Formato desconocido, sin códec o archivo dañado: los códecs de Windows fallan de muchas maneras distintas.
            // La galería lo explica en la tarjeta y sigue con las demás.
            return null;
        }
    }

    private static BitmapSource Upright(BitmapSource image, int orientation)
    {
        var (angle, isMirrored) = orientation switch
        {
            2 => (0, true),
            3 => (180, false),
            4 => (180, true),
            5 => (270, true),
            6 => (90, false),
            7 => (90, true),
            8 => (270, false),
            _ => (0, false),
        };
        if (angle == 0 && !isMirrored)
        {
            return image;
        }

        var transform = new TransformGroup();
        if (isMirrored)
        {
            transform.Children.Add(new ScaleTransform(-1, 1));
        }

        transform.Children.Add(new RotateTransform(angle));
        return new TransformedBitmap(image, transform);
    }

    private static BitmapSource OnWhite(BitmapSource image)
    {
        if (image.Format != PixelFormats.Bgra32 && image.Format != PixelFormats.Pbgra32 && image.Format != PixelFormats.Rgba64)
        {
            return image;
        }

        var source = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var stride = source.PixelWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);
        for (var index = 0; index < pixels.Length; index += 4)
        {
            // Color premultiplicado: basta sumar lo que le falta de opacidad.
            var white = (byte)(255 - pixels[index + 3]);
            pixels[index] += white;
            pixels[index + 1] += white;
            pixels[index + 2] += white;
            pixels[index + 3] = 255;
        }

        return BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
    }
}
