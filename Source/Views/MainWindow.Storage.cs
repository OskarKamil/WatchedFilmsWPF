using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using WatchedFilmsTracker.Source.Managers;
using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.Views;

public partial class MainWindow
{
    private void RefreshFolderSettings()
    {
        var folders = StorageFolders.Current;
        bool configured = folders.Collections.Length > 0;
        CollectionsFolderText.Text = configured ? folders.Collections : "No collections folder selected";
        OpenCollectionsFolderButton.IsEnabled = configured;
        SnapshotsFolderText.Text = folders.Snapshots;
        bool automatic = folders.CustomSnapshots.Length == 0;
        SnapshotsLocationLabel.Text = !automatic
            ? "Custom location"
            : configured
                ? "Automatic location in your collections folder"
                : "Automatic location in Documents";
        AutomaticSnapshotsButton.Visibility = automatic ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ChooseCollectionsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChooseStorageFolder(true));
    }

    private void ChooseSnapshotsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChooseStorageFolder(false));
    }

    private void AutomaticSnapshots_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChangeFolders(StorageFolders.Current with { CustomSnapshots = string.Empty }));
    }

    private bool ChooseStorageFolder(bool collections)
    {
        var dialog = new StorageFolderDialog(collections) { Owner = this };
        if (dialog.ShowDialog() != true)
            return false;

        var current = StorageFolders.Current;
        if (StorageFolders.Same(dialog.SelectedFolder, collections ? current.Collections : current.CustomSnapshots))
        {
            // Re-selecting a missing location explicitly requests its recreation.
            Directory.CreateDirectory(dialog.SelectedFolder);
            return true;
        }

        return ChangeFolders(collections
            ? current with { Collections = dialog.SelectedFolder }
            : current with { CustomSnapshots = dialog.SelectedFolder });
    }

    private bool ChangeFolders(StorageFolders next)
    {
        var previous = StorageFolders.Current;
        bool collectionsChanged = !StorageFolders.Same(previous.Collections, next.Collections);
        string destination = collectionsChanged ? next.Collections : next.Snapshots;
        bool move = false;
        var proposed = next.ProposedMove(previous);
        if (proposed != null && !Path.Exists(proposed.Destination))
        {
            var choice = MessageBox.Show(this,
                $"Move the entire folder and everything inside it?\n\nFrom\n{proposed.Source}\n\nTo\n{proposed.Destination}" +
                "\n\nChoose No to leave the existing files in place and use the new location going forward.",
                "Move existing folder?", MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
                MessageBoxResult.Cancel);
            if (choice == MessageBoxResult.Cancel)
                return false;
            move = choice == MessageBoxResult.Yes;
        }

        if (!move && Directory.Exists(destination) &&
            (collectionsChanged || !StorageFolders.Same(previous.Snapshots, destination)))
        {
            string message = $"Use this existing folder?\n\n{destination}";
            if (proposed != null)
                message +=
                    "\n\nThe old files will stay where they are. Choose a new folder name to move them together.";
            if (MessageBox.Show(this, message, "Use existing folder?", MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return false;
        }

        try
        {
            next.Apply(previous, move);
        }
        finally
        {
            RefreshFolderSettings();
            UpdateCollectionActions(GetCurrentlyOpenedTabWorkingTextFile());
        }

        return true;
    }

    private void UseCollectionsFolder(Action<string> action)
    {
        RunFolderAction(() =>
        {
            if (SettingsManager.CollectionsFolder.Length == 0 && !ChooseStorageFolder(true))
                return;

            string folder = SettingsManager.CollectionsFolder;
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException($"The collections folder is unavailable.\n\n{folder}\n\n" +
                                                     "Reconnect the drive or choose another folder in Program Settings.");
            action(folder);
        });
    }

    private void SaveLocally(object sender, RoutedEventArgs e)
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is not CollectionFile collection)
            return;

        UseCollectionsFolder(folder =>
        {
            if (collection.IsInCollectionsFolder())
                collection.Save();
            else
                collection.SaveAs(folder);
        });
    }

    private void ButtonOpenFileLocally_Click(object sender, RoutedEventArgs e)
    {
        UseCollectionsFolder(folder =>
        {
            var dialog = new OpenFileDialog
            {
                Title = "Open from collections folder",
                Filter = "Text files (*.txt), (*.csv)|*.txt;*.csv",
                InitialDirectory = folder
            };
            if (dialog.ShowDialog(this) == true)
                OpenedFilesManager.CreateNewCollectionFile(dialog.FileName);
        });
    }

    private void OpenLocalFolderButton_Click(object sender, RoutedEventArgs e)
    {
        UseCollectionsFolder(OpenFolder);
    }

    private void OpenSnapshotsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => OpenFolder(Directory.CreateDirectory(StorageFolders.Current.Snapshots).FullName));
    }

    private static void OpenFolder(string directory)
    {
        Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
    }

    private void RunFolderAction(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or InvalidOperationException or Win32Exception or FormatException)
        {
            MessageBox.Show(this, exception.Message, "Collection storage", MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}