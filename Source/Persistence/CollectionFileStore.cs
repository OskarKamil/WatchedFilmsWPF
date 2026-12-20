using System.IO;
using WatchedFilmsTracker.Source.BackgroundServices;
using WatchedFilmsTracker.Source.Managers;
using WatchedFilmsTracker.Source.Models;
using WatchedFilmsTracker.Source.Persistence.Csv;
using WatchedFilmsTracker.Source.Persistence.Json;

namespace WatchedFilmsTracker.Source.Persistence;

/// <summary>Coordinates record and companion persistence; knows nothing about WPF.</summary>
internal sealed class CollectionFileStore
{
    private readonly CsvReader reader = new();
    private readonly CsvWriter writer = new();

    public (CollectionDataSnapshot Data, Metadata Metadata) Load(string path)
    {
        Metadata metadata = MetadataStore.Load(path);
        metadata.Delimiter = DelimiterOptions.IsSupported(metadata.Delimiter)
            ? metadata.Delimiter
            : reader.DetectDelimiter(path);
        return (reader.Read(path, metadata.Delimiter), metadata);
    }

    public void Save(string path, CollectionDataSnapshot data, Metadata metadata)
    {
        metadata.Delimiter = DelimiterOptions.IsSupported(metadata.Delimiter) ? metadata.Delimiter : "\t";
        // Finish writing beside the destination before touching an existing collection.
        string temporaryPath = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        string? snapshotPath = null;
        try
        {
            writer.Write(temporaryPath, data, metadata.Delimiter!);
            if (File.Exists(path))
            {
                if (SettingsManager.FileSnapshotsEnabled)
                    snapshotPath = FileChangesSnapshotService.CreateNewSnapshot(path);

                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }

        MetadataStore.Save(path, metadata);
        if (snapshotPath != null)
            FileChangesSnapshotService.DeleteOldestSnapshots(snapshotPath, SettingsManager.SnapshotsPerFile);
    }
}