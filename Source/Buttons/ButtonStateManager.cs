using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.Buttons;

internal static class ButtonStateManager
{
    public static void UpdateAllButton(CollectionFile? collectionFile)
    {
        ButtonManager.EnableButtons(ButtonManager.AlwaysActiveButtons);
        ButtonManager.SetButtonsState(ButtonManager.OpenedFileButtons, collectionFile != null);
        UpdateUnsavedChanges(collectionFile);
        UpdateSelectedCells(collectionFile);
        UpdateAtLeastOneRecord(collectionFile);
        UpdateFileExistsOnDiskButtons(collectionFile);
        UpdateFileIsNotInLocalMyDataDirectoryButtons(collectionFile);
        UpdateCollectionType(collectionFile);
    }

    private static void UpdateCollectionType(CollectionFile? collectionFile)
    {
        // throw new NotImplementedException();
    }

    private static void UpdateFileExistsOnDiskButtons(CollectionFile? collectionFile)
    {
        if (collectionFile?.DoesExistOnDisk() == true)
            ButtonManager.EnableButtons(ButtonManager.FileExistsOnDiskButtons);
        else
            ButtonManager.DisableButtons(ButtonManager.FileExistsOnDiskButtons);
    }

    private static void UpdateFileIsNotInLocalMyDataDirectoryButtons(CollectionFile? collectionFile)
    {
        if (collectionFile != null && !collectionFile.DoesExistInLocalMyDataFolder())
            ButtonManager.EnableButtons(ButtonManager.FileIsNotInLocalMyDataDirectoryButtons);
        else
            ButtonManager.DisableButtons(ButtonManager.FileIsNotInLocalMyDataDirectoryButtons);
    }

    public static void UpdateUnsavedChanges(CollectionFile? collectionFile)
    {
        if (collectionFile?.HasUnsavedChanges == true)
            ButtonManager.EnableButtons(ButtonManager.UnsavedChangeButtons);
        else
            ButtonManager.DisableButtons(ButtonManager.UnsavedChangeButtons);
    }

    private static void UpdateAtLeastOneRecord(CollectionFile? collectionFile)
    {
        if (collectionFile?.HasAtLeastOneRecord() == true)
            ButtonManager.EnableButtons(ButtonManager.AtLeastOneRecordButtons);
        else
            ButtonManager.DisableButtons(ButtonManager.AtLeastOneRecordButtons);
    }

    internal static void UpdateSelectedCells(CollectionFile? collectionFile)
    {
        if (collectionFile?.HasSelectedCells() == true)
            ButtonManager.EnableButtons(ButtonManager.SelectedCellsButtons);
        else
            ButtonManager.DisableButtons(ButtonManager.SelectedCellsButtons);
    }
}