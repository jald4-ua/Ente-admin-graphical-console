using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using EnteAdmin.Core.Domain;
using EnteAdmin.Core.Presentation;

namespace EnteAdmin.App.Views;

public partial class UsersView : UserControl
{
    public UsersView() => InitializeComponent();

    private void OpenCalendar(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).FindName("CalendarPopup") is Popup { Child: Calendar calendar } popup)
        {
            calendar.DisplayDateStart = DateTime.Today.AddDays(1);
            popup.IsOpen = true;
        }
    }

    private void PickDate(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is Calendar { SelectedDate: { } date, DataContext: UserDetailViewModel detail } calendar)
        {
            detail.ExpiryText = date.ToString(ExpiryDate.InputFormat, SpanishFormat.Culture);
            ((Popup)calendar.Parent).IsOpen = false;

            // El calendario retiene el ratón tras elegir un día y se perdería el siguiente clic.
            Mouse.Capture(null);
        }
    }

    private void CopyLoginCommand(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(((UsersViewModel)DataContext).LoginCommandText);
        }
        catch (COMException)
        {
            // Otra aplicación tiene bloqueado el portapapeles. La orden sigue visible para copiarla a mano.
        }
    }
}
