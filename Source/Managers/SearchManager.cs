using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Data;
using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.Managers;

internal static class SearchManager
{
    public static void ApplyFilter(DataGrid grid, string searchText)
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
        string query = searchText.Trim();
        if (query.Length == 0 && view.Filter == null)
            return;

        // WPF cannot change the filter during a row edit.
        if (!grid.CommitEdit(DataGridEditingUnit.Row, true))
            return;

        view.Filter = query.Length == 0
            ? null
            : item => item is RecordModel record && record.Cells.Any(cell =>
                cell.Value.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    public static void RefreshAfterChange(DataGrid grid)
    {
        ICollectionView view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
        if (view.Filter == null)
            return;

        // Let WPF finish processing collection notifications before rechecking changed cell values.
        grid.Dispatcher.InvokeAsync(() =>
        {
            if (view.Filter != null && view is not IEditableCollectionView { IsEditingItem: true })
                view.Refresh();
        });
    }
}