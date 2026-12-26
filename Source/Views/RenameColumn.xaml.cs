using System.ComponentModel;
using System.Windows;

namespace WatchedFilmsTracker.Source.Views;

/// <summary>
///     Interaction logic for RenameColumn.xaml
/// </summary>
public partial class RenameColumnDialog : Window
{
    public enum CustomDialogResult
    {
        Cancel,
        Confirm
    }

    public RenameColumnDialog()
    {
        InitializeComponent();
        Closing += OnDialogClosing;
    }

    public CustomDialogResult Result { get; private set; }
    public string NewColumnName { get; set; }

    private void CancelButton(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Cancel;
        Close();
    }

    private void ConfirmButton(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Confirm;
        NewColumnName = TextBoxColumnName.Text;
        Close();
    }

    private void OnDialogClosing(object sender, CancelEventArgs e)
    {
        if (Result == default) Result = CustomDialogResult.Cancel;
    }

    private void RenameColumnDialog_Loaded(object sender, RoutedEventArgs e)
    {
        TextBoxColumnName.Text = NewColumnName;
    }
}