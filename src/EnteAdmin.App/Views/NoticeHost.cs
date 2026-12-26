using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EnteAdmin.App.Views;

/// <summary>
/// Contenedor de avisos. Al aparecer uno lo lleva a la vista y lo anuncia: los lectores de pantalla no detectan
/// solos el contenido nuevo.
/// </summary>
public sealed class NoticeHost : ContentControl
{
    public NoticeHost()
    {
        Focusable = false;
        Visibility = Visibility.Collapsed;
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        Visibility = newContent is null ? Visibility.Collapsed : Visibility.Visible;
        if (newContent is null || !IsLoaded)
        {
            return;
        }

        Dispatcher.InvokeAsync(
            () =>
            {
                BringIntoView();
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            },
            DispatcherPriority.Background);
    }
}
