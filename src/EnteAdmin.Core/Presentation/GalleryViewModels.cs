using EnteAdmin.Core.Photos;

namespace EnteAdmin.Core.Presentation;

/// <summary>Una foto en la galería, unida a la fila sobre la que actúan los botones.</summary>
public sealed class PhotoCardViewModel(PhotoRef photo, PhotoImage image, ResultRowViewModel row, string? group, Action<PhotoCardViewModel> select, Action<PhotoCardViewModel> enlarge)
    : ObservableObject
{
    private bool _isSelected;

    public PhotoRef Photo { get; } = photo;

    public PhotoImage Image { get; } = image;

    public ResultRowViewModel Row { get; } = row;

    public string? Group { get; } = group;

    public bool CanEnlarge => !Photo.IsVideo;

    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    public void Select() => select(this);

    public void Enlarge() => enlarge(this);
}

/// <summary>Título de un grupo. Lleva casilla cuando las acciones se aplican al grupo entero.</summary>
public sealed record GalleryHeader(string Title, ResultRowViewModel? CheckedRow);

/// <summary>Una línea de tarjetas. Trocear en líneas permite crear solo las que están a la vista.</summary>
public sealed record GalleryLine(IReadOnlyList<PhotoCardViewModel> Cards)
{
    public const int CardsPerLine = 4;
}

/// <summary>Foto en grande con anterior y siguiente.</summary>
public sealed class PhotoViewerViewModel : ObservableObject
{
    private readonly IReadOnlyList<PhotoCardViewModel> _cards;
    private readonly PhotoLoader _loader;
    private int _index;

    public PhotoViewerViewModel(IReadOnlyList<PhotoCardViewModel> cards, PhotoCardViewModel first, PhotoLoader loader)
    {
        // Las copias de un duplicado son la misma imagen: verla dos veces seguidas no aporta nada.
        _cards = [.. cards.Where(card => card.CanEnlarge).DistinctBy(card => card.Image.Id)];
        _loader = loader;
        _index = Math.Max(0, _cards.ToList().FindIndex(card => card.Image == first.Image));
        PreviousCommand = new AsyncCommand(() => MoveAsync(-1), () => _index > 0);
        NextCommand = new AsyncCommand(() => MoveAsync(1), () => _index < _cards.Count - 1);
        Request();
    }

    public AsyncCommand PreviousCommand { get; }

    public AsyncCommand NextCommand { get; }

    public PhotoCardViewModel Current => _cards[_index];

    public string Position => $"{_index + 1} de {_cards.Count}";

    /// <summary>Se llama al cerrar la ventana.</summary>
    public void Close() => _loader.Leave(Current.Image);

    private Task MoveAsync(int step)
    {
        _loader.Leave(Current.Image);
        _index += step;
        Request();
        Raise(nameof(Current));
        Raise(nameof(Position));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        return Task.CompletedTask;
    }

    private void Request()
    {
        _loader.Enter(Current.Image);
        _loader.Prioritize(Current.Image);
    }
}
