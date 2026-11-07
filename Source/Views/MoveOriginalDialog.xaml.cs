using System.ComponentModel;
using System.Windows;

namespace WatchedFilmsTracker.Source.Views;

public partial class MoveOriginalDialog : Window
{
    public enum CustomDialogResult
    {
        Cancel,
        Move,
        Copy
    }

    public MoveOriginalDialog()
    {
        InitializeComponent();
        Closing += OnDialogClosing;
    }

    public CustomDialogResult Result { get; private set; }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Cancel;
        Close();
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Copy;
        Close();
    }

    private void MoveButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Move;
        Close();
    }

    private void OnDialogClosing(object sender, CancelEventArgs e)
    {
        if (Result == default) Result = CustomDialogResult.Cancel;
    }
}