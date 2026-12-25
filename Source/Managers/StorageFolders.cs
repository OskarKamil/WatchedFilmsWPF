using System.IO;
using WatchedFilmsTracker.Source.BackgroundServices;

namespace WatchedFilmsTracker.Source.Managers;

/// <summary>Collections are opt-in. An empty snapshot override follows the executable.</summary>
internal sealed record StorageFolders(string Collections, string CustomSnapshots)
{
    public static string DefaultCollections => Path.Combine(AppContext.BaseDirectory, "MyCollections");
    public static string DefaultSnapshots => Path.Combine(AppContext.BaseDirectory, "Snapshots");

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

    public string Snapshots => CustomSnapshots.Length > 0 ? CustomSnapshots : DefaultSnapshots;

    public static bool Same(string? first, string? second)
    {
        return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInside(string path, string folder)
    {
        if (folder.Length == 0)
            return false;
        string prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        return path.Length > prefix.Length && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public void Validate()
    {
        if (Same(Collections, Snapshots) || IsInside(Collections, Snapshots) || IsInside(Snapshots, Collections))
            throw new IOException(
                "Choose separate folders for collections and snapshots. Neither can be inside the other.");
    }

    public FolderMove? ProposedMove(StorageFolders previous)
    {
        // A saved custom location from an earlier build may contain the other folder.
        // Never offer to move both trees when only one setting is changing.
        bool collectionsChanged = !Same(Collections, previous.Collections);
        string source = collectionsChanged ? previous.Collections : previous.Snapshots;
        string destination = collectionsChanged ? Collections : Snapshots;
        string other = collectionsChanged ? previous.Snapshots : previous.Collections;
        if (Same(source, destination) || !Directory.Exists(source) || Same(source, other) || IsInside(other, source))
            return null;

        return new FolderMove(source, destination);
    }

    public void Apply(StorageFolders previous, bool moveExisting)
    {
        Validate();
        FolderMove? move = moveExisting
            ? ProposedMove(previous) ??
              throw new IOException("The original folder is no longer available.")
            : null;

        // Keep a copy of the saved session as well as live tabs, which can still contain unsaved edits.
        var session = SettingsManager.SessionFilePaths!;
        string active = SettingsManager.ActiveSessionFilePath;
        string last = SettingsManager.LastPath;
        try
        {
            move?.Start(true);
            if (!Same(Collections, previous.Collections))
                Directory.CreateDirectory(Collections);
            if (!Same(Snapshots, previous.Snapshots))
                Directory.CreateDirectory(Snapshots);

            if (move != null)
            {
                if (Same(move.Source, previous.Collections))
                    move.UpdateHistories(Snapshots);
                SettingsManager.SessionFilePaths = session.Select(move.Redirect).ToArray();
                SettingsManager.ActiveSessionFilePath = move.Redirect(active);
                SettingsManager.LastPath = move.Redirect(last);
            }

            SettingsManager.CollectionsFolder = Collections;
            SettingsManager.CustomSnapshotsFolder = Same(Snapshots, DefaultSnapshots) ? string.Empty : CustomSnapshots;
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
        {
            string path = move.Redirect(collection.Filepath);
            if (!Same(collection.Filepath, path))
                collection.Relocate(path);
        }

        move.Finish();
    }
}