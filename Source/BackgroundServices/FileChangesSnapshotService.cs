using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using WatchedFilmsTracker.Source.Managers;

namespace WatchedFilmsTracker.Source.BackgroundServices;

/// <summary>Preserves the previous on-disk collection independently of the active tab.</summary>
internal static class FileChangesSnapshotService
{
    private const string SnapshotFormat = "'snapshot_'yyyyMMdd_HHmmss_fffffff";

    internal static string HistoryFolder(string snapshots, string path)
    {
        // Use the full Windows path so equally named files have separate histories.
        string fullPath = Path.GetFullPath(path);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant()));
        string name = Path.GetFileName(fullPath);
        return Path.Combine(snapshots,
            $"{name[..Math.Min(name.Length, 100)]}_{Convert.ToHexString(hash, 0, 8)}");
    }

    public static string CreateNewSnapshot(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = HistoryFolder(StorageFolders.Current.Snapshots, fullPath);

        try
        {
            Directory.CreateDirectory(directory);
            string extension = Path.GetExtension(fullPath);
            DateTime timestamp = DateTime.UtcNow;
            string snapshotPath;
            do
            {
                string filename = timestamp.ToString(SnapshotFormat, CultureInfo.InvariantCulture) + extension;
                snapshotPath = Path.Combine(directory, filename);
                timestamp = timestamp.AddTicks(1);
            } while (File.Exists(snapshotPath));

            File.Copy(fullPath, snapshotPath);
            return snapshotPath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Could not create a snapshot in '{directory}'. " +
                                  $"The original file was left unchanged.\n\n{exception.Message}", exception);
        }
    }

    public static void DeleteOldestSnapshots(string latestSnapshot, int keep)
    {
        try
        {
            // File.Copy preserves the source's last-write time. Sort by the UTC snapshot name instead.
            var previous = Directory.EnumerateFiles(Path.GetDirectoryName(latestSnapshot)!,
                    "snapshot_*" + Path.GetExtension(latestSnapshot))
                .Where(file => !string.Equals(file, latestSnapshot, StringComparison.OrdinalIgnoreCase) &&
                               DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), SnapshotFormat,
                                   CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                .OrderDescending(StringComparer.Ordinal);

            foreach (string file in previous.Skip(keep - 1))
                File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A cleanup failure must not turn a completed save into a failed save.
            Debug.WriteLine($"Could not remove old file snapshots: {exception.Message}");
        }
    }
}