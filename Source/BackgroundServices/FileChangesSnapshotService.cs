using System.Diagnostics;
using System.Globalization;
using System.IO;
using WatchedFilmsTracker.Source.ManagingRecords;
using WatchedFilmsTracker.Source.Views;

namespace WatchedFilmsTracker.Source.BackgroundServices;

internal class FileChangesSnapshotService
{
    private const int MaxNumberOfSnapshots = 5;

    private static readonly string FilePattern = "snapshot_*.txt";
    private static string _snapshotDirectory = "";
    private static string[]? _snapshotFiles;
    internal static CollectionFile? FileManager { get; set; }

    public static void CreateNewSnapshot(CollectionFile collectionFile)
    {
        collectionFile.WriteTextFile(_snapshotDirectory + "/" + $"snapshot_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        int numberOfSnapshots = GetSnapshotFiles().Length;
        if (numberOfSnapshots > MaxNumberOfSnapshots)
            DeleteOldestSnapshots(numberOfSnapshots - MaxNumberOfSnapshots);
    }

    public static void CreateSnapshotFolderIfNotExist()
    {
        string currentDirectory = Environment.CurrentDirectory;
        _snapshotDirectory = Path.Combine(currentDirectory, "filesSnapshot");

        if (!Directory.Exists(_snapshotDirectory))
            Directory.CreateDirectory(_snapshotDirectory);
    }

    private static void DeleteOldestSnapshots(int number)
    {
        try
        {
            List<(string fileName, DateTime dateTime)> fileDateTimeList =
                new List<(string fileName, DateTime dateTime)>();
            foreach (string file in _snapshotFiles!)
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                string dateText = fileName.Replace("snapshot_", "");

                if (DateTime.TryParseExact(dateText, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime dateTime)) fileDateTimeList.Add((file, dateTime));
            }

            Debug.WriteLine($"Length of {nameof(fileDateTimeList)} list: {fileDateTimeList.Count}");

            var sortedFiles = fileDateTimeList.OrderBy(x => x.dateTime).Select(x => x.fileName).ToArray();
            for (int i = 0; i < number; i++) File.Delete(sortedFiles[i]);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"An error occured: {ex.Message}");
        }
    }

    private static string[] GetSnapshotFiles()
    {
        try
        {
            _snapshotFiles = Directory.GetFiles(_snapshotDirectory, FilePattern);
        }
        catch (Exception ex)
        {
            Debug.Print($"An error occured: {ex.Message}");
        }

        Debug.WriteLine($"number of snapshots: {_snapshotFiles!.Length}");

        return _snapshotFiles;
    }

    public static void SubscribeToSaveCompletedEvent(MainWindow mainWindow)
    {
        //FileManager.SavedComplete += HandleSaveCompleted;
    }
}