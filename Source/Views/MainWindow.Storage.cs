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
    internal Func<OpenFolderDialog, Window, bool?> ShowFolderPicker { get; init; } =
        (picker, owner) => picker.ShowDialog(owner);

    internal Func<Window, string, MessageBoxResult> ConfirmMove { get; init; } = (owner, message) =>
        MessageBox.Show(owner, message, "Move files?", MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
            MessageBoxResult.Cancel);

    private void RefreshFolderSettings()
    {
        var folders = StorageFolders.Current;
        bool configured = folders.Collections.Length > 0;
        CollectionsFolderText.Text = configured ? folders.Collections : "No collections folder selected";
        OpenCollectionsFolderButton.IsEnabled = configured;
        RestoreCollectionsFolderButton.IsEnabled =
            !StorageFolders.Same(folders.Collections, StorageFolders.DefaultCollections);
        SnapshotsFolderText.Text = folders.Snapshots;
        RestoreSnapshotsFolderButton.IsEnabled =
            !StorageFolders.Same(folders.Snapshots, StorageFolders.DefaultSnapshots);
    }

    private void ChooseCollectionsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChooseFolder(true));
    }

    private void ChooseSnapshotsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChooseFolder(false));
    }

    private void RestoreCollectionsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() =>
            ChangeFolders(StorageFolders.Current with { Collections = StorageFolders.DefaultCollections }));
    }

    private void RestoreSnapshotsFolder_Click(object sender, RoutedEventArgs e)
    {
        RunFolderAction(() => ChangeFolders(StorageFolders.Current with { CustomSnapshots = string.Empty }));
    }

    private bool ChooseFolder(bool collections)
    {
        var current = StorageFolders.Current;
        string initial = collections ? current.Collections : current.Snapshots;
        var picker = new OpenFolderDialog
        {
            Title = collections ? "Choose collections folder" : "Choose snapshots folder",
            InitialDirectory = Directory.Exists(initial)
                ? initial
                : collections
                    ? StorageFolders.Documents
                    : AppContext.BaseDirectory
        };
        if (ShowFolderPicker(picker, this) != true)
            return false;

        string folder = Path.TrimEndingDirectorySeparator(picker.FolderName);
        if (StorageFolders.Same(folder, initial))
            return true;

        return ChangeFolders(collections
            ? current with { Collections = folder }
            : current with { CustomSnapshots = folder });
    }

    private bool ChangeFolders(StorageFolders next)
    {
        next.Validate();
        var previous = StorageFolders.Current;
        bool move = false;
        var proposed = next.ProposedMove(previous);
        if (proposed != null && proposed.CanMoveFiles())
        {
            var choice = ConfirmMove(this, "Move all files, including files in subfolders, to the new location?" +
                                           $"\n\nFrom\n{proposed.Source}\n\nTo\n{proposed.Destination}" +
                                           "\n\nIf a name is taken, the incoming file gets a number such as (2)." +
                                           "\n\nChoose No to use the new folder and leave the files where they are.");
            if (choice is not (MessageBoxResult.Yes or MessageBoxResult.No))
                return false;
            move = choice == MessageBoxResult.Yes;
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
            if (SettingsManager.CollectionsFolder.Length == 0 && !ChooseFolder(true))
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