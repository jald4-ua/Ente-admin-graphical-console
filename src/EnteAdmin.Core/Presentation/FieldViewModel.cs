using EnteAdmin.Core.Tasks;

namespace EnteAdmin.Core.Presentation;

public sealed class FieldViewModel : ObservableObject
{
    private readonly IFilePicker _picker;
    private string _text = string.Empty;
    private string? _unit;
    private bool _isOn;
    private FieldChoice? _choice;
    private string? _error;

    public FieldViewModel(FieldSpec spec, IFilePicker picker)
    {
        Spec = spec;
        _picker = picker;
        _unit = spec.Units.Count > 0 ? spec.Units[0] : null;
        _choice = spec.Choices.Count > 0 ? spec.Choices[0] : null;
        PickCommand = new AsyncCommand(() =>
        {
            Pick();
            return Task.CompletedTask;
        });
    }

    public FieldSpec Spec { get; }

    /// <summary>Bajo «Más opciones» todo es opcional y no hace falta repetirlo.</summary>
    public string Label => Spec.IsRequired || Spec.IsAdvanced || Spec.Kind == FieldKind.Toggle ? Spec.Label : $"{Spec.Label} (opcional)";

    public AsyncCommand PickCommand { get; }

    public string Text
    {
        get => _text;
        set
        {
            if (Set(ref _text, value))
            {
                Error = null;
            }
        }
    }

    public string? Unit
    {
        get => _unit;
        set
        {
            if (Set(ref _unit, value))
            {
                Error = null;
            }
        }
    }

    public bool IsOn
    {
        get => _isOn;
        set => Set(ref _isOn, value);
    }

    public FieldChoice? Choice
    {
        get => _choice;
        set => Set(ref _choice, value);
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>Rellena el campo desde otra tarea. Para un archivo, el valor es solo el nombre sugerido.</summary>
    public void Fill(string value)
    {
        switch (Spec.Kind)
        {
            case FieldKind.SaveFile:
                Text = string.Empty;
                SuggestedName = value;
                break;
            case FieldKind.Toggle:
                IsOn = value.Length > 0;
                break;
            case FieldKind.Choice:
                Choice = Spec.Choices.FirstOrDefault(choice => choice.Value == value) ?? Choice;
                break;
            default:
                Text = value;
                break;
        }
    }

    public void Reset()
    {
        Text = string.Empty;
        IsOn = false;
        SuggestedName = null;
        Choice = Spec.Choices.Count > 0 ? Spec.Choices[0] : null;
        Unit = Spec.Units.Count > 0 ? Spec.Units[0] : null;
        Error = null;
    }

    /// <summary>Añade el valor validado al diccionario. Devuelve false si hay un error, que queda a la vista.</summary>
    public bool Collect(IDictionary<string, string> values)
    {
        if (Spec.Kind == FieldKind.Toggle)
        {
            if (IsOn)
            {
                values[Spec.Key] = "true";
            }

            return true;
        }

        var (value, error) = Spec.Validate(Spec.Kind == FieldKind.Choice ? Choice?.Value : Text, Unit);
        Error = error;
        if (value is not null)
        {
            values[Spec.Key] = value;
        }

        return error is null;
    }

    private string? SuggestedName { get; set; }

    private void Pick()
    {
        var path = Spec.Kind == FieldKind.Folder
            ? _picker.PickFolder(Spec.Label)
            : _picker.PickSaveFile(Spec.Label, SuggestedName ?? string.Empty);
        if (path is not null)
        {
            Text = path;
        }
    }
}
