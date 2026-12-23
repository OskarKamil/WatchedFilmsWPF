using System.IO;
using WatchedFilmsTracker.Source.BackgroundServices;

namespace WatchedFilmsTracker.Source.Managers;

/// <summary>An empty override follows the collections folder or the Windows Documents folder.</summary>
internal sealed record StorageFolders(string Collections, string CustomSnapshots)
{
    public const string DefaultCollectionsName = "MyCollections";
    public const string DefaultSnapshotsName = "Snapshots";

    public static StorageFolders Current =>
        new(SettingsManager.CollectionsFolder, SettingsManager.CustomSnapshotsFolder);

    public static string Documents
    {
        get
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolderOption.DoNotVerify);
            return documents.Length > 0
                ? documents
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        }
    }

    public string Snapshots => CustomSnapshots.Length > 0
        ? CustomSnapshots
        : Path.Combine(Collections.Length > 0 ? Collections : Path.Combine(Documents, "WatchedFilmsTracker"),
            DefaultSnapshotsName);

    public static bool Same(string? first, string? second)
    {
        return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInside(string path, string folder)
    {
        return folder.Length > 0 && path.StartsWith(
            Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }

    public static string ChildFolder(string parent, string name)
    {
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "123456789¹²³".Contains(stem[3])))
            throw new ArgumentException("Enter a valid Windows folder name without a path.");

        return Path.Combine(parent, name);
    }

    // Moving a collections folder also moves any snapshots inside it. On first setup,
    // only the previously automatic snapshots may need moving.
    public FolderMove? ProposedMove(StorageFolders previous)
    {
        if (!Same(Collections, previous.Collections) && Directory.Exists(previous.Collections))
            return new FolderMove(previous.Collections, Collections);

        if (!Same(Snapshots, previous.Snapshots) && Directory.Exists(previous.Snapshots))
            return new FolderMove(previous.Snapshots, Snapshots);

        return null;
    }

    public void Apply(StorageFolders previous, bool moveExisting)
    {
        FolderMove? move = moveExisting
            ? ProposedMove(previous) ??
              throw new IOException("The original folder is no longer available.")
            : null;
        var next = move == null ? this : this with { CustomSnapshots = move.Redirect(CustomSnapshots) };
        if (Same(next.Collections, next.Snapshots) || IsInside(next.Collections, next.Snapshots))
            throw new IOException("Choose a snapshots folder separate from the collections folder or inside it.");

        bool movingCollections = move != null && Same(move.Source, previous.Collections);
        if (move != null && !movingCollections && IsInside(next.Collections, move.Source))
            throw new IOException("Choose a collections folder outside the current snapshots folder.");

        // Keep a copy of the saved session as well as live tabs, which can still contain unsaved edits.
        var session = SettingsManager.SessionFilePaths!;
        string active = SettingsManager.ActiveSessionFilePath;
        string last = SettingsManager.LastPath;
        try
        {
            move?.Start();
            if (!Same(Collections, previous.Collections))
                Directory.CreateDirectory(Collections);
            if (!Same(next.Snapshots, previous.Snapshots))
                Directory.CreateDirectory(next.Snapshots);

            if (movingCollections)
                move!.UpdateHistories(next.Snapshots);
            if (move != null)
            {
                SettingsManager.SessionFilePaths = session.Select(move.Redirect).ToArray();
                SettingsManager.ActiveSessionFilePath = move.Redirect(active);
                SettingsManager.LastPath = move.Redirect(last);
            }

            SettingsManager.CollectionsFolder = next.Collections;
            SettingsManager.CustomSnapshotsFolder = next.CustomSnapshots;
            SettingsManager.SaveToConfFile();
        }
        catch
        {
            SettingsManager.CollectionsFolder = previous.Collections;
            SettingsManager.CustomSnapshotsFolder = previous.CustomSnapshots;
            SettingsManager.SessionFilePaths = session;
            SettingsManager.ActiveSessionFilePath = active;
            SettingsManager.LastPath = last;
            move?.RollBack();
            throw;
        }

        if (move == null)
            return;

        foreach (var collection in OpenedFilesManager.OpenedFiles)
            if (IsInside(collection.Filepath, move.Source))
                collection.Relocate(move.Redirect(collection.Filepath));

        move.Finish();
    }
}