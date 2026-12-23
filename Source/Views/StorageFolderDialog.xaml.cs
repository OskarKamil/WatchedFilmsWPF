using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WatchedFilmsTracker.Source.Managers;

namespace WatchedFilmsTracker.Source.Views;

public partial class StorageFolderDialog : Window
{
    public StorageFolderDialog(bool collections)
    {
        InitializeComponent();
        string current = collections ? SettingsManager.CollectionsFolder : SettingsManager.CustomSnapshotsFolder;
        Title = collections ? "Collections folder" : "Snapshots folder";
        DescriptionText.Text = collections && current.Length == 0
            ? "No collections folder is set. Choose a name and location."
            : $"Choose a name for your {(collections ? "collections" : "snapshots")} folder, then select its parent folder.";
        FolderNameTextBox.Text = current.Length > 0 ? Path.GetFileName(current)
            : collections ? StorageFolders.DefaultCollectionsName : StorageFolders.DefaultSnapshotsName;
        FolderNameTextBox.SelectAll();
        FolderNameTextBox.Focus();
    }

    public string SelectedFolder { get; private set; } = string.Empty;

    private void FolderNameChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            string name = StorageFolders.ChildFolder("", FolderNameTextBox.Text);
            PreviewText.Text = $"“{name}” will be created inside the folder you select.";
            ChooseLocationButton.IsEnabled = true;
        }
        catch (ArgumentException exception)
        {
            PreviewText.Text = exception.Message;
            ChooseLocationButton.IsEnabled = false;
        }
    }

    private void ChooseLocation_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog
        {
            Title = $"Choose the parent folder for {FolderNameTextBox.Text}",
            InitialDirectory = StorageFolders.Documents
        };
        if (picker.ShowDialog(this) != true)
            return;

        SelectedFolder = StorageFolders.ChildFolder(picker.FolderName, FolderNameTextBox.Text);
        DialogResult = true;
    }
}