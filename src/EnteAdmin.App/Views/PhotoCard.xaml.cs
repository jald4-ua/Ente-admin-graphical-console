using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EnteAdmin.Core.Photos;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App.Views;

/// <summary>Tarjeta de la galería. Pide su foto al aparecer en pantalla y renuncia a ella al salir.</summary>
public partial class PhotoCard : UserControl
{
    private PhotoCardViewModel? _card;
    private PhotoLoader? _loader;

    public PhotoCard()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        IsVisibleChanged += (_, _) => Attach();
        DataContextChanged += (_, _) => Attach();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _card?.Select();
        if (e.ClickCount == 2)
        {
            _card?.Enlarge();
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Space:
                _card?.Select();
                e.Handled = true;
                break;
            case Key.Enter:
                _card?.Enlarge();
                e.Handled = true;
                break;
        }
    }

    private void EnlargeClick(object sender, RoutedEventArgs e) => _card?.Enlarge();

    private void Attach()
    {
        var card = IsLoaded && IsVisible ? DataContext as PhotoCardViewModel : null;
        if (card == _card)
        {
            return;
        }

        Detach();
        if (card is null || GalleryLoading.GetLoader(this) is not { } loader)
        {
            return;
        }

        _card = card;
        _loader = loader;
        _card.PropertyChanged += UpdateFrame;
        UpdateFrame(null, null);
        _loader.Enter(_card.Image);
    }

    private void Detach()
    {
        if (_card is null)
        {
            return;
        }

        _card.PropertyChanged -= UpdateFrame;
        _loader!.Leave(_card.Image);
        _card = null;
        _loader = null;
    }

    private void UpdateFrame(object? sender, System.ComponentModel.PropertyChangedEventArgs? e)
    {
        var isSelected = _card!.IsSelected;
        Frame.BorderBrush = (Brush)FindResource(isSelected ? "Accent" : "Line");
        Frame.Background = (Brush)FindResource(isSelected ? "AccentSoft" : "Surface");
        var isDiscarded = _card.Photo.Tag == PhotoTag.Discarded;
        TagFrame.Background = (Brush)FindResource(isDiscarded ? "BadSoft" : "GoodSoft");
        TagText.Foreground = (Brush)FindResource(isDiscarded ? "Bad" : "Good");
    }
}
