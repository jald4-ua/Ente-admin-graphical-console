using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace EnteAdmin.App.Views;

/// <summary>Imagen que se crea desde los bytes en memoria, al tamaño justo para no gastar memoria de más.</summary>
public sealed class JpegImage : Image
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data),
        typeof(byte[]),
        typeof(JpegImage),
        new PropertyMetadata(null, static (element, _) => ((JpegImage)element).Rebuild()));

    public byte[]? Data
    {
        get => (byte[]?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Ancho en píxeles. Cero: tamaño completo.</summary>
    public int DecodeWidth { get; set; }

    private void Rebuild()
    {
        if (Data is not { } data)
        {
            Source = null;
            return;
        }

        using var stream = new MemoryStream(data);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = DecodeWidth;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        Source = image;
    }
}
