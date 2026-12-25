using System.IO;
using WatchedFilmsTracker.Source.Managers;

namespace WatchedFilmsTracker.Source.BackgroundServices;

/// <summary>Keep the move reversible until the new locations and session paths have been saved.</summary>
internal sealed class FolderMove(string source, string destination)
{
    private readonly List<FileInfo> copiedFiles = new();
    private readonly Dictionary<string, string> copiedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<string> createdDirectories = new();
    private readonly Stack<string> originalDirectories = new();
    private readonly Stack<(string Old, string New)> renamedHistories = new();
    private bool renamed;

    public string Source => source;
    public string Destination => destination;

    public string Redirect(string path)
    {
        if (copiedPaths.TryGetValue(path, out string? copy))
            return copy;

        return renamed && StorageFolders.IsInside(path, source)
            ? Path.Combine(destination, Path.GetRelativePath(source, path))
            : path;
    }

    private bool CanMoveDirectory()
    {
        return !StorageFolders.Same(destination, source) && !StorageFolders.IsInside(destination, source) &&
               !StorageFolders.IsInside(source, destination) && Directory.GetParent(source) != null &&
               !StorageFolders.Same(source, StorageFolders.Documents) &&
               !StorageFolders.Same(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), source) &&
               !StorageFolders.IsInside(AppContext.BaseDirectory, source) &&
               new DirectoryInfo(source).LinkTarget == null;
    }

    public bool CanMoveFiles()
    {
        return CanMoveDirectory() && Directory.EnumerateFiles(source, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Any();
    }

    public void Start(bool mergeExisting = false)
    {
        if (!CanMoveDirectory())
            throw new IOException("This folder cannot be moved. Leave it in place and choose a new location.");

        bool existing = Directory.Exists(destination);
        if (Path.Exists(destination) && (!mergeExisting || !existing))
            throw new IOException($"The destination already exists.\n\n{destination}");

        if (!existing && StorageFolders.Same(Path.GetPathRoot(source), Path.GetPathRoot(destination)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            Directory.Move(source, destination);
            renamed = true;
            return;
        }

        // An existing picker destination can already contain unrelated collections.
        // Copy without overwriting and keep the originals until the settings commit.
        CopyDirectory(new DirectoryInfo(source), destination, existing);
    }

    private void CopyDirectory(DirectoryInfo directory, string target, bool keepSource = false)
    {
        if (directory.LinkTarget != null || (Directory.Exists(target) && new DirectoryInfo(target).LinkTarget != null))
            throw new IOException($"Cannot merge linked folders.\n\n{directory.FullName}\n{target}");
        if (!Directory.Exists(target))
        {
            Directory.CreateDirectory(target);
            createdDirectories.Push(target);
        }

        if (!keepSource)
            originalDirectories.Push(directory.FullName);

        var collectionNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in directory.EnumerateFileSystemInfos())
        {
            if (item.LinkTarget != null)
                throw new IOException($"Cannot move a linked file or folder.\n\n{item.FullName}");

            if (item is DirectoryInfo child)
            {
                string childTarget = Path.Combine(target, child.Name);
                if (File.Exists(childTarget))
                    childTarget = Path.Combine(target, AvailableName(target, child.Name, [string.Empty]));
                CopyDirectory(child, childTarget);
            }
            else if (item is FileInfo file)
            {
                string path = DestinationFile(file, target, collectionNames);
                file.CopyTo(path, false);
                copiedPaths.Add(file.FullName, path);
                copiedFiles.Add(file);
            }
        }
    }

    private static string DestinationFile(FileInfo file, string target, Dictionary<string, string> collectionNames)
    {
        // CSV and TXT files with the same stem share one JSON companion. Reserve the
        // whole set even when the incoming collection currently has no companion.
        const string companion = ".metadata.json";
        bool sidecar = file.Name.EndsWith(companion, StringComparison.OrdinalIgnoreCase);
        bool collection = sidecar || file.Extension.ToLowerInvariant() is ".csv" or ".txt";
        string extension = sidecar ? file.Name[^companion.Length..] : file.Extension;
        if (extension.Length == file.Name.Length)
        {
            extension = string.Empty;
            collection = false;
        }

        string stem = file.Name[..^extension.Length];
        if (!collection)
            return Path.Combine(target, AvailableName(target, stem, [extension]) + extension);

        if (!collectionNames.TryGetValue(stem, out string? name))
        {
            name = AvailableName(target, stem, [".csv", ".txt", companion]);
            collectionNames.Add(stem, name);
        }

        return Path.Combine(target, name + extension);
    }

    private static string AvailableName(string target, string stem, string[] extensions)
    {
        bool Taken(string path)
        {
            return Path.Exists(path) || OpenedFilesManager.FindOpenFile(path) != null;
        }

        string candidate = stem;
        for (int suffix = 2; extensions.Any(ext => Taken(Path.Combine(target, candidate + ext))); suffix++)
            candidate = $"{stem} ({suffix})";
        return candidate;
    }

    public void UpdateHistories(string snapshots)
    {
        if (!Directory.Exists(snapshots) || !Directory.EnumerateDirectories(snapshots).Any())
            return;

        // Only re-key histories for incoming files. A merge can rename the file as well as its folder.
        var paths = renamed
            ? CollectionFiles(destination, snapshots).Select(file =>
                (Old: Path.Combine(source, Path.GetRelativePath(destination, file)), New: file))
            : copiedPaths.Where(pair => Path.GetExtension(pair.Key).ToLowerInvariant() is ".csv" or ".txt")
                .Select(pair => (Old: pair.Key, New: pair.Value)).ToArray();
        foreach (var (oldPath, file) in paths)
        {
            string history = FileChangesSnapshotService.HistoryFolder(snapshots, oldPath);
            if (!Directory.Exists(history))
                continue;

            string updated = FileChangesSnapshotService.HistoryFolder(snapshots, file);
            if (Directory.Exists(updated))
            {
                CopyDirectory(new DirectoryInfo(history), updated);
            }
            else
            {
                Directory.Move(history, updated);
                renamedHistories.Push((history, updated));
            }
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
        RemoveCopies(true);
    }

    public void Finish()
    {
        try
        {
            RemoveCopies(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"The new folder is in use. Some originals remain in '{source}'.\n\n{exception.Message}",
                exception);
        }
    }

    private void RemoveCopies(bool rollback)
    {
        // Only remove our own unchanged files. Never recursively delete either tree.
        foreach (var file in copiedFiles)
        {
            var copy = new FileInfo(copiedPaths[file.FullName]);
            var original = new FileInfo(file.FullName);
            if (copy.Exists && copy.Length == file.Length && copy.LastWriteTimeUtc == file.LastWriteTimeUtc &&
                original.Exists && original.Length == file.Length && original.LastWriteTimeUtc == file.LastWriteTimeUtc)
                (rollback ? copy : original).Delete();
            else if (!rollback)
                throw new IOException($"A file changed during the move.\n\n{file.FullName}");
        }

        foreach (string directory in rollback ? createdDirectories : originalDirectories)
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
    }
}