using System.IO;
using WatchedFilmsTracker.Source.BackgroundServices;

namespace WatchedFilmsTracker.Source.Managers;

/// <summary>One-time upgrades for existing installations, before the saved session is restored.</summary>
internal static class ProgramMigration
{
    private static string CollectionsPath => Path.Combine(AppContext.BaseDirectory, "MyData");
    private static string SnapshotsPath => Path.Combine(AppContext.BaseDirectory, "filesSnapshot");

    private static string[] ObsoleteFiles =>
    [
        Path.Combine(AppContext.BaseDirectory, "ExampleFile.csv"),
        Path.Combine(AppContext.BaseDirectory, "ReadMe.txt")
    ];

    public static bool NeedsUpgrade(string? previousVersion, bool configExists)
    {
        // An unpacked 0.14 release can have both bundled files before it ever writes settings.conf.
        if (!configExists)
            return Directory.Exists(CollectionsPath) || Directory.Exists(SnapshotsPath) ||
                   ObsoleteFiles.Any(File.Exists);

        // An absent version in an existing config predates 0.15. An unknown tag is not evidence of that.
        return string.IsNullOrWhiteSpace(previousVersion) ||
               (CheckForUpdateService.GetVersionNumber(previousVersion) is { } number && number < new Version(0, 15));
    }

    public static string? MigrateTo015()
    {
        var collections = new DirectoryInfo(CollectionsPath);
        var snapshots = new DirectoryInfo(SnapshotsPath);
        string[] obsoleteFiles = ObsoleteFiles;

        var collectionsMove = PlanRename(collections, StorageFolders.DefaultCollections);
        var snapshotsMove = PlanRename(snapshots, StorageFolders.DefaultSnapshots);

        if (collections.Exists)
            SettingsManager.CollectionsFolder = collectionsMove?.Destination ?? collections.FullName;

        if (snapshots.Exists)
        {
            string path = snapshotsMove?.Destination ?? snapshots.FullName;
            SettingsManager.CustomSnapshotsFolder = StorageFolders.Same(path, StorageFolders.DefaultSnapshots)
                ? string.Empty
                : path;
        }

        try
        {
            snapshotsMove?.Start();
            collectionsMove?.Start();
            if (collectionsMove != null && snapshotsMove != null)
                collectionsMove.UpdateHistories(StorageFolders.Current.Snapshots);

            foreach (string file in obsoleteFiles)
                if (File.Exists(file))
                    File.Delete(file);

            string Redirect(string path)
            {
                if (obsoleteFiles.Contains(path, StringComparer.OrdinalIgnoreCase))
                    return string.Empty;
                path = snapshotsMove?.Redirect(path) ?? path;
                return collectionsMove?.Redirect(path) ?? path;
            }

            SettingsManager.SessionFilePaths = SettingsManager.SessionFilePaths!.Select(Redirect).ToArray();
            SettingsManager.ActiveSessionFilePath = Redirect(SettingsManager.ActiveSessionFilePath);
            SettingsManager.LastPath = Redirect(SettingsManager.LastPath);
            SettingsManager.SaveToConfFile();
        }
        catch
        {
            collectionsMove?.RollBack();
            snapshotsMove?.RollBack();
            throw;
        }

        // If two histories were merged, remove their old copies only after saving.
        // A cleanup warning must not roll back a committed upgrade.
        try
        {
            collectionsMove?.Finish();
            return null;
        }
        catch (IOException exception)
        {
            return exception.Message;
        }
    }

    private static FolderMove? PlanRename(DirectoryInfo source, string preferred)
    {
        if (!source.Exists || source.LinkTarget != null)
            return null;

        string destination = preferred;
        for (int suffix = 2; Path.Exists(destination); suffix++)
            destination = $"{preferred} ({suffix})";

        return new FolderMove(source.FullName, destination);
    }
}