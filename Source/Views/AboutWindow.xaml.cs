using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace WatchedFilmsTracker.Source.Views;

public partial class AboutWindow
{
    public AboutWindow()
    {
        InitializeComponent();
        LabelAuthor.Content = ProgramInformation.Copyright;
        LabelProgramName.Content = ProgramInformation.Name;
        LabelVersion.Content = ProgramInformation.DisplayVersion;
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Debug.WriteLine("Tried to open hyperlink");
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
    }

    private void CloseWindow(object sender, RoutedEventArgs e)
    {
        Close();
    }
}