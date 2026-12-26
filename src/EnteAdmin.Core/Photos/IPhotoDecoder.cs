namespace EnteAdmin.Core.Photos;

public interface IPhotoDecoder
{
    /// <summary>
    /// Convierte un original en un JPEG reducido y ya girado. Devuelve nulo si Windows no sabe abrir el formato.
    /// Se llama fuera del hilo de la interfaz.
    /// </summary>
    byte[]? CreatePreview(byte[] original);
}
