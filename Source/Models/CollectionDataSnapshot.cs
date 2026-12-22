namespace WatchedFilmsTracker.Source.Models;

/// <summary>
///     An immutable copy of the live collection's column names and cell values.
///     Keeps statistics independent of persistence and WPF controls, and permits
///     query execution on a background thread while the collection is edited.
/// </summary>
public sealed class CollectionDataSnapshot
{
    public CollectionDataSnapshot(IEnumerable<string> columns, IEnumerable<IEnumerable<string>> rows,
        IEnumerable<int>? generatedColumnIndexes = null)
    {
        Columns = Array.AsReadOnly(columns.ToArray());
        GeneratedColumnIndexes = Array.AsReadOnly(generatedColumnIndexes?.ToArray() ?? []);
        Rows = Array.AsReadOnly(rows
            .Select(row => (IReadOnlyList<string>)Array.AsReadOnly(row.ToArray()))
            .ToArray());
    }

    public IReadOnlyList<string> Columns { get; }

    /// <summary>Columns available to live queries but excluded from the collection file.</summary>
    public IReadOnlyList<int> GeneratedColumnIndexes { get; }

    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }
}