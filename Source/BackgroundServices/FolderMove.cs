using System.IO;
using WatchedFilmsTracker.Source.Managers;

namespace WatchedFilmsTracker.Source.BackgroundServices;

/// <summary>Moves one dedicated directory without merging. Keep the operation reversible until settings are saved.</summary>
internal sealed class FolderMove(string source, string destination)
{
    private readonly List<string> copiedDirectories = new();
    private readonly List<FileInfo> copiedFiles = new();
    private readonly Stack<(string Old, string New)> renamedHistories = new();
    private string? copyRoot;
    private bool renamed;

    public string Source => source;
    public string Destination => destination;

    public string Redirect(string path)
    {
        return StorageFolders.IsInside(path, source)
            ? Path.Combine(destination, Path.GetRelativePath(source, path))
            : path;
    }

    public void Start()
    {
        if (Path.Exists(destination))
            throw new IOException(
                $"The destination already exists. Choose a new folder to move into.\n\n{destination}");
        if (StorageFolders.IsInside(destination, source) || StorageFolders.IsInside(source, destination))
            throw new IOException("Choose a destination outside the original folder.");
        if (Directory.GetParent(source) == null || StorageFolders.Same(source, StorageFolders.Documents) ||
            StorageFolders.Same(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), source) ||
            StorageFolders.IsInside(AppContext.BaseDirectory, source) || new DirectoryInfo(source).LinkTarget != null)
            throw new IOException("This folder cannot be moved. Leave it in place and choose a new location.");

        string parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        if (StorageFolders.Same(Path.GetPathRoot(source), Path.GetPathRoot(destination)))
        {
            Directory.Move(source, destination);
            renamed = true;
            return;
        }

        // Directory.Move cannot cross drives. Publish the complete copy before removing any originals.
        copyRoot = Path.Combine(parent, $".wft-{Guid.NewGuid():N}");
        CopyDirectory(new DirectoryInfo(source));
        Directory.Move(copyRoot, destination);
        copyRoot = destination;
    }

    private void CopyDirectory(DirectoryInfo directory)
    {
        string relative = Path.GetRelativePath(source, directory.FullName);
        Directory.CreateDirectory(Path.Combine(copyRoot!, relative));
        copiedDirectories.Add(relative);
        foreach (var item in directory.EnumerateFileSystemInfos())
        {
            if (item.LinkTarget != null)
                throw new IOException($"Cannot move a linked file or folder across drives.\n\n{item.FullName}");

            if (item is DirectoryInfo child)
            {
                CopyDirectory(child);
            }
            else if (item is FileInfo file)
            {
                file.CopyTo(Path.Combine(copyRoot!, relative, file.Name));
                copiedFiles.Add(file);
            }
        }
    }

    public void UpdateHistories(string snapshots)
    {
        if (!Directory.Exists(snapshots) || !Directory.EnumerateDirectories(snapshots).Any())
            return;

        // History identifiers include the absolute path. Re-key closed collections as well as open ones.
        foreach (string file in CollectionFiles(destination, snapshots))
        {
            string oldPath = Path.Combine(source, Path.GetRelativePath(destination, file));
            string history = FileChangesSnapshotService.HistoryFolder(snapshots, oldPath);
            if (!Directory.Exists(history))
                continue;

            string updated = FileChangesSnapshotService.HistoryFolder(snapshots, file);
            Directory.Move(history, updated);
            renamedHistories.Push((history, updated));
        }
    }

    private static IEnumerable<string> CollectionFiles(string root, string snapshots)
    {
        foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos())
            if (entry is DirectoryInfo directory)
            {
                if (StorageFolders.Same(directory.FullName, snapshots) || directory.LinkTarget != null)
                    continue;
                foreach (string file in CollectionFiles(directory.FullName, snapshots))
                    yield return file;
            }
            else if (entry.Extension.ToLowerInvariant() is ".csv" or ".txt")
            {
                yield return entry.FullName;
            }
    }

    public void RollBack()
    {
        while (renamedHistories.TryPop(out var history))
            Directory.Move(history.New, history.Old);
        if (renamed)
            Directory.Move(destination, source);
        else if (copyRoot != null)
            RemoveCopiedTree(copyRoot);
    }

    public void Finish()
    {
        if (copyRoot == null)
            return;
        try
        {
            RemoveCopiedTree(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"The new folder is in use. Some originals remain in '{source}'.\n\n{exception.Message}",
                exception);
        }
    }

    private void RemoveCopiedTree(string root)
    {
        // Never recursively delete a source. New files or edits during the copy must stay in place.
        foreach (var file in copiedFiles)
        {
            string path = Path.Combine(root, Path.GetRelativePath(source, file.FullName));
            var current = new FileInfo(path);
            if (current.Exists && current.Length == file.Length && current.LastWriteTimeUtc == file.LastWriteTimeUtc)
                current.Delete();
        }

        foreach (string directory in copiedDirectories.AsEnumerable().Reverse())
            Directory.Delete(Path.Combine(root, directory));
    }
}