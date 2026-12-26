using System.Windows;
using EnteAdmin.Core.Photos;

namespace EnteAdmin.App.Views;

/// <summary>Hace llegar el cargador de fotos a las tarjetas de la galería.</summary>
public static class GalleryLoading
{
    public static readonly DependencyProperty LoaderProperty = DependencyProperty.RegisterAttached(
        "Loader",
        typeof(PhotoLoader),
        typeof(GalleryLoading),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    public static PhotoLoader? GetLoader(DependencyObject element) => (PhotoLoader?)element.GetValue(LoaderProperty);

    public static void SetLoader(DependencyObject element, PhotoLoader? value) => element.SetValue(LoaderProperty, value);
}
