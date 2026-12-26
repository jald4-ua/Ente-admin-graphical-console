using System.IO;
using System.Windows;
using EnteAdmin.Core.Presentation;
using Microsoft.Win32;

namespace EnteAdmin.App;

/// <summary>Cuadros de Windows para elegir carpetas y archivos.</summary>
public sealed class FilePicker : IFilePicker
{
    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    public string? PickSaveFile(string title, string suggestedName)
    {
        // El nombre viene de Ente y puede tener caracteres que Windows no admite.
        var safeName = string.Concat(suggestedName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = safeName,
            Filter = "Todos los archivos|*.*",

            // La CLI nunca sobrescribe, así que preguntar si se quiere reemplazar llevaría a engaño.
            OverwritePrompt = false,
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }
}
