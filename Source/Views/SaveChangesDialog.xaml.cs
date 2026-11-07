using System.ComponentModel;
using System.Windows;

namespace WatchedFilmsTracker.Source.Views;

public partial class SaveChangesDialog : Window
{
    public enum CustomDialogResult
    {
        Cancel,
        Save,
        NotSave
    }

    public SaveChangesDialog(string? collectionPath = null)
    {
        InitializeComponent();
        CollectionPathText.Text = string.IsNullOrWhiteSpace(collectionPath) ? "New unsaved collection" : collectionPath;
        Closing += OnDialogClosing;
    }

    public CustomDialogResult Result { get; private set; }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Cancel;
        Close();
    }

    private void NoButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.NotSave;
        Close();
    }

    private void OnDialogClosing(object sender, CancelEventArgs e)
    {
        if (Result == default) Result = CustomDialogResult.Cancel;
    }

    private void YesButton_Click(object sender, RoutedEventArgs e)
    {
        Result = CustomDialogResult.Save;
        Close();
    }
}