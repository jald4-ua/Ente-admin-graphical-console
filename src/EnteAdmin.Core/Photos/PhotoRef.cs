namespace EnteAdmin.Core.Photos;

public enum PhotoTag
{
    None,
    Kept,
    Discarded,
    Favorite,
}

/// <summary>
/// Una foto de un resultado. <paramref name="ImageId"/> es el archivo que se descarga para verla: las copias idénticas
/// de un duplicado comparten el mismo, y así solo se baja una.
/// </summary>
public sealed record PhotoRef(string ImageId, string Name, string Detail, string? Kind, long? SizeBytes, PhotoTag Tag = PhotoTag.None)
{
    // Por encima de esto se espera a que la persona lo pida.
    private const long AutomaticLimitBytes = 60L * 1024 * 1024;

    public bool IsVideo => Kind == "video";

    public bool IsLarge => SizeBytes > AutomaticLimitBytes;

    public string TagText => Tag switch
    {
        PhotoTag.Kept => "Se conserva",
        PhotoTag.Discarded => "Copia de más",
        PhotoTag.Favorite => "Favorita",
        _ => string.Empty,
    };
}
