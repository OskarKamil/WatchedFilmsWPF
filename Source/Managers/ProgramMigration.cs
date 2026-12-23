using System.IO;
using WatchedFilmsTracker.Source.BackgroundServices;

namespace WatchedFilmsTracker.Source.Managers;

/// <summary>One-time upgrades for existing installations, before the saved session is restored.</summary>
internal static class ProgramMigration
{
    public static bool NeedsUpgrade(string? previousVersion)
    {
        // An absent version in an existing config predates 0.15. An unknown tag is not evidence of that.
        return string.IsNullOrWhiteSpace(previousVersion) ||
               (CheckForUpdateService.GetVersionNumber(previousVersion) is { } number && number < new Version(0, 15));
    }

    public static void MigrateTo015()
    {
        string root = AppContext.BaseDirectory;
        var collections = new DirectoryInfo(Path.Combine(root, "MyData"));
        var snapshots = new DirectoryInfo(Path.Combine(root, "filesSnapshot"));
        string example = Path.Combine(root, "ExampleFile.csv");

        var collectionsMove = PlanRename(collections, root, StorageFolders.DefaultCollectionsName);
        var snapshotsMove = PlanRename(snapshots, collectionsMove?.Source ?? root, StorageFolders.DefaultSnapshotsName);

        if (collections.Exists)
            SettingsManager.CollectionsFolder = collectionsMove?.Destination ?? collections.FullName;

        if (snapshots.Exists)
            SettingsManager.CustomSnapshotsFolder = snapshotsMove?.Destination ?? snapshots.FullName;
        if (collectionsMove != null)
            SettingsManager.CustomSnapshotsFolder = collectionsMove.Redirect(SettingsManager.CustomSnapshotsFolder);

        // An empty override lets the default Snapshots folder follow future collection moves.
        if (collectionsMove != null && snapshotsMove != null &&
            Path.GetFileName(snapshotsMove.Destination) == StorageFolders.DefaultSnapshotsName)
            SettingsManager.CustomSnapshotsFolder = string.Empty;

        try
        {
            // Nest snapshots first so the collections rename carries them along, including on rollback.
            snapshotsMove?.Start();
            collectionsMove?.Start();
            if (collectionsMove != null && snapshotsMove != null)
                collectionsMove.UpdateHistories(StorageFolders.Current.Snapshots);

            if (File.Exists(example))
                File.Delete(example);

            string Redirect(string path)
            {
                if (StorageFolders.Same(path, example))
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
    }

    private static FolderMove? PlanRename(DirectoryInfo source, string parent, string name)
    {
        if (!source.Exists || source.LinkTarget != null)
            return null;

        string preferred = Path.Combine(parent, name);
        string destination = preferred;
        for (int suffix = 2; Path.Exists(destination); suffix++)
            destination = $"{preferred} ({suffix})";

        return new FolderMove(source.FullName, destination);
    }
}