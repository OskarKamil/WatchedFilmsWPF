namespace WatchedFilmsTracker.Source.ViewModels;

public sealed record CollectionActionState
{
    public bool HasOpenCollection { get; init; }
    public bool HasRecords { get; init; }
    public bool HasSelectedCells { get; init; }
    public bool CanEditSelectedColumn { get; init; }
    public bool HasUnsavedChanges { get; init; }
    public bool CanOpenContainingFolder { get; init; }
    public bool CanSaveLocally { get; init; }
    public bool CanSaveAll { get; init; }
}