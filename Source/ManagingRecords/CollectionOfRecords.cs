using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WatchedFilmsTracker.Source.Managers;
using WatchedFilmsTracker.Source.ManagingDataGrid;
using WatchedFilmsTracker.Source.Models;
using WatchedFilmsTracker.Source.Views;

namespace WatchedFilmsTracker.Source.ManagingRecords;

/// <summary>
///     Represents a collection of record models bound to a DataGrid.
///     This class manages creation, insertion and manipulation of records
///     and coordinates updates with the associated <see cref="CollectionFile" /> and <see cref="DataGridManager" />.
/// </summary>
public class CollectionOfRecords
{
    private readonly CollectionFile _collectionFile;
    private readonly HashSet<RecordModel> _subscribedRecords = new();

    /// <summary>
    ///     A cached list of DataGridTextColumn instances. Used for operations that need column metadata.
    /// </summary>
    public List<DataGridTextColumn> Columns = new();

    private int _changeDeferralDepth;
    private bool _hasDeferredChange;

    public CollectionOfRecords(CollectionFile collectionFile)
    {
        _collectionFile = collectionFile;

        ObservableCollectionOfRecords = new ObservableCollection<RecordModel>();
        ObservableCollectionOfRecords.CollectionChanged += Records_CollectionChanged;
        DataGridManager = new DataGridManager(collectionFile.DataGrid, ObservableCollectionOfRecords);
        DataGridManager.Changed += DataGridManager_Changed;
    }

    /// <summary>
    ///     The observable collection of records used as the ItemsSource for the DataGrid.
    /// </summary>
    public ObservableCollection<RecordModel> ObservableCollectionOfRecords { get; }

    /// <summary>
    ///     Manager responsible for DataGrid operations (adding/removing/renaming columns, etc.).
    ///     Internal to allow coordination within the assembly while hiding it from external consumers.
    /// </summary>
    internal DataGridManager DataGridManager { get; }

    /// <summary>
    ///     Raised when a record is added, removed or reordered, when a cell value changes,
    ///     or when the persisted column structure changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Copies the datasource in storage order, independent of filtering and visual column order.</summary>
    public CollectionDataSnapshot CreateSnapshot()
    {
        return new CollectionDataSnapshot(
            DataGridManager.ColumnsAndDataTypes.Select(column =>
                column.DataGridTextColumn.Header?.ToString() ?? string.Empty),
            ObservableCollectionOfRecords.Select(record => record.Cells.Select(cell => cell.Value)));
    }

    /// <summary>
    ///     Creates an empty record and adds it to the list of records.
    ///     Sets all cells of the new record as Number type. TO BE CHANGED LATER
    /// </summary>
    public void AddEmptyRecordToList()
    {
        RecordModel newRecord = new RecordModel(new List<Cell>());

        for (int i = 0; i < DataGridManager.DataGrid.Columns.Count; i++)
        {
            CellDataType newCellCellDataType = DataGridManager.ColumnsAndDataTypes[i].CellDataType;
            newRecord.AddNewCell(newCellCellDataType);
        }

        // Adding ID to the new record if ID column exists
        int indexOfColumnId = DataGridManager.GetIdOfColumnByHeader("#");
        if (indexOfColumnId != -1)
            newRecord.Cells[indexOfColumnId].Value = (ObservableCollectionOfRecords.Count + 1).ToString();

        if (SettingsManager.DefaultDateIsToday)
        {
            string formattedString = DateTime.Now.ToString("dd/MM/yyyy");
            int columnId = DataGridManager.GetIdOfColumnByHeader("Watch date");
            if (columnId != -1)
                newRecord.Cells[columnId].Value = formattedString;
        }

        ObservableCollectionOfRecords.Add(newRecord);
        _collectionFile.DataGrid.SelectedCells.Clear();
        _collectionFile.DataGrid.SelectedItem = newRecord;
        _collectionFile.DataGrid.ScrollIntoView(_collectionFile.DataGrid.SelectedItem);

        StartEditingRecord(newRecord);
    }

    public void AddRecordFromText(string text, string delimiter)
    {
        RecordModel newRecord = new RecordModel(new List<Cell>());
        List<string> values = text.Split(delimiter).ToList();

        for (int i = 0; i < DataGridManager.ColumnsAndDataTypes.Count; i++)
            newRecord.AddNewCell(i < values.Count ? values[i] : string.Empty);

        //int indexOfColumnID = DataGridManager.GetIdOfColumnByHeader("#");
        //if (indexOfColumnID != -1)
        //    newRecord.Cells[indexOfColumnID].NumberValue = (ObservableCollectionOfRecords.Count + 1);

        ObservableCollectionOfRecords.Add(newRecord);
    }

    public void AddRecordFromStringList(List<string> list, string delimiter)
    {
        RecordModel newRecord = new RecordModel(new List<Cell>());

        for (int i = 0; i < DataGridManager.ColumnsAndDataTypes.Count; i++)
            newRecord.AddNewCell(i < list.Count ? list[i] : string.Empty);

        //int indexOfColumnID = DataGridManager.GetIdOfColumnByHeader("#");
        //if (indexOfColumnID != -1)
        //    newRecord.Cells[indexOfColumnID].NumberValue = (ObservableCollectionOfRecords.Count + 1);

        ObservableCollectionOfRecords.Add(newRecord);
    }

    /// <summary>
    ///     Creates a DataGridTextColumn with header `#` at index 0.
    /// </summary>
    public DataGridTextColumn CreateColumnWithIds()
    {
        BeginChangeDeferral();
        try
        {
            var newColumnInformation = CreateNewColumnAtIndex(0, "#");
            var newColumn = newColumnInformation.DataGridTextColumn;
            newColumn.DisplayIndex = 0;
            newColumn.IsReadOnly = true;
            newColumn.CanUserReorder = false;

            newColumn.Binding = new Binding("Cells[0].Value");
            newColumn.SortMemberPath = "Cells[0].ComparableValue";

            for (int i = 0; i < ObservableCollectionOfRecords.Count; i++)
            {
                ObservableCollectionOfRecords[i].Cells[0].Value = (i + 1).ToString();
                ObservableCollectionOfRecords[i].Cells[0].CellDataType = CellDataType.Number;
            }

            newColumnInformation.CellDataType = CellDataType.Number;
            return newColumn;
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public void CreateDefaultColumnsForCommonCollectionType()
    {
        foreach (string columnHeader in _collectionFile.CommonCollectionType.DefaultColumnHeaders)
            CreateNewColumn(columnHeader);
    }

    public DataGridTextColumn CreateNewColumn(string columnHeader)
    {
        BeginChangeDeferral();
        try
        {
            // todo DataGridManager should have columnsDataTypes, and each time column is inserted in the middle, it will update cells
            var column = DataGridManager.AddColumn(columnHeader);
            foreach (var recordModel in ObservableCollectionOfRecords) recordModel.AddNewCell(CellDataType.String);

            int indexOfNewCell = DataGridManager.DataGrid.Columns.Count - 1;

            column.Binding = new Binding($"Cells[{indexOfNewCell}].Value");

            return column;
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public ColumnInformation CreateNewColumnAtIndex(int index, string columnHeader)
    {
        BeginChangeDeferral();
        try
        {
            ColumnInformation column = DataGridManager.AddColumnAtIndex(index, columnHeader);
            foreach (var recordModel in ObservableCollectionOfRecords) recordModel.InsertNewCellAt(index);
            column.DataGridTextColumn.Binding = new Binding($"Cells[{index}].Value");

            ShiftBindingAfterInsertion(0);
            return column;
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public void DeleteAllRecords()
    {
        if (ObservableCollectionOfRecords.Count > 0)
            ObservableCollectionOfRecords.Clear();
    }

    public void DeleteColumnAt(int columnId)
    {
        BeginChangeDeferral();
        try
        {
            foreach (RecordModel recordModel in ObservableCollectionOfRecords) recordModel.Cells.RemoveAt(columnId);

            DataGridManager.RemoveColumnAt(columnId);
            for (int i = columnId; i < DataGridManager.DataGrid.Columns.Count; i++)
                // Cast the column to DataGridBoundColumn or DataGridTextColumn
                if (DataGridManager.DataGrid.Columns[i] is DataGridBoundColumn boundColumn)
                    // Update the binding to refer to the correct cell index after a column is removed
                    boundColumn.Binding = new Binding($"Cells[{i}].Value");
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public void DeleteRecordFromList(RecordModel selected)
    {
        if (selected == null) return;

        int selectedIndex = ObservableCollectionOfRecords.IndexOf(selected);

        if (ObservableCollectionOfRecords.Count == 0 || selectedIndex < 0) return;

        BeginChangeDeferral();
        try
        {
            int indexOfColumnId = DataGridManager.GetIdOfColumnByHeader("#");
            if (indexOfColumnId != -1)
            {
                int selectedIdColumnValue = int.Parse(selected.Cells[indexOfColumnId].Value);
                ObservableCollectionOfRecords.Remove(selected);
                RefreshFurtherIDs(selectedIdColumnValue);
            }
            else
            {
                ObservableCollectionOfRecords.Remove(selected);
            }
        }
        finally
        {
            EndChangeDeferral();
        }

        // selecting the next record
        _collectionFile.DataGrid.SelectedCells.Clear();
        if (selectedIndex + 0 == _collectionFile.DataGrid.Items.Count)
            _collectionFile.DataGrid.SelectedIndex = selectedIndex - 1;
        else
            _collectionFile.DataGrid.SelectedIndex = selectedIndex - 0;
    }

    public void IdentifyColumnForDeletion()
    {
        int columnId;
        var selectedCells = DataGridManager.DataGrid.SelectedCells;

        if (selectedCells.Count > 0)
        {
            var firstSelectedColumn = selectedCells.Select(sc => sc.Column).FirstOrDefault();
            columnId = DataGridManager.DataGrid.Columns.IndexOf(firstSelectedColumn);
        }
        else
        {
            Debug.WriteLine("no selected cells");
            return;
        }

        DeleteColumnAt(columnId);
    }

    public void PopulateListWithData(List<List<string>> list, string delimiter)
    {
        foreach (var record in list) AddRecordFromStringList(record, delimiter);
    }

    internal void ReplaceContents(List<DataGridTextColumn> columns, List<List<string>> records)
    {
        BeginChangeDeferral();
        try
        {
            ObservableCollectionOfRecords.Clear();
            DataGridManager.DataGrid.Columns.Clear();
            DataGridManager.ColumnsAndDataTypes.Clear();

            Columns = columns;
            DataGridManager.BuildColumnsFromList(Columns);
            PopulateListWithData(records, "\t");
            CreateColumnWithIds();
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public void RefreshFurtherIDs(int idOfSelected)
    {
        int indexOfColumnId = DataGridManager.GetIdOfColumnByHeader("#");
        if (indexOfColumnId != -1)
            foreach (var record in ObservableCollectionOfRecords)
                if (idOfSelected <= int.Parse(record.Cells[indexOfColumnId].Value))
                {
                    int currentIndex = int.Parse(record.Cells[indexOfColumnId].Value);
                    record.Cells[indexOfColumnId].Value = (currentIndex - 1).ToString();
                }
    }

    internal void RenameColumn()
    {
        var selectedCells = DataGridManager.DataGrid.SelectedCells;

        if (selectedCells.Count > 0)
        {
            var firstSelectedColumn = selectedCells.Select(sc => sc.Column).FirstOrDefault();
            var columnId = DataGridManager.DataGrid.Columns.IndexOf(firstSelectedColumn);
            var renameColumnDialog = new RenameColumnDialog
            {
                NewColumnName = firstSelectedColumn.Header.ToString(),
                Owner = Application.Current.MainWindow
            };
            renameColumnDialog.ShowDialog();
            if (renameColumnDialog.Result == RenameColumnDialog.CustomDialogResult.Confirm)
                DataGridManager.RenameColumnAt(columnId, renameColumnDialog.NewColumnName);
        }
        else
        {
            Debug.WriteLine("no selected cells");
        }
    }

    private void AdjustColumnsRepresentation(object sender, EventArgs e)
    {
        //throw new NotImplementedException();
    }

    private void OnChanged()
    {
        if (_changeDeferralDepth > 0)
        {
            _hasDeferredChange = true;
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void BeginChangeDeferral()
    {
        _changeDeferralDepth++;
    }

    private void EndChangeDeferral()
    {
        _changeDeferralDepth--;
        if (_changeDeferralDepth == 0 && _hasDeferredChange)
        {
            _hasDeferredChange = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Record_CellValueChanged(object? sender, EventArgs e)
    {
        OnChanged();
    }

    private void DataGridManager_Changed(object? sender, EventArgs e)
    {
        OnChanged();
    }

    private void Records_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SynchronizeRecordSubscriptions();
        OnChanged();
    }

    private void SynchronizeRecordSubscriptions()
    {
        HashSet<RecordModel> currentRecords = ObservableCollectionOfRecords.ToHashSet();

        foreach (RecordModel removedRecord in _subscribedRecords.Except(currentRecords).ToList())
        {
            removedRecord.CellValueChanged -= Record_CellValueChanged;
            _subscribedRecords.Remove(removedRecord);
        }

        foreach (RecordModel addedRecord in currentRecords.Except(_subscribedRecords))
        {
            addedRecord.CellValueChanged += Record_CellValueChanged;
            _subscribedRecords.Add(addedRecord);
        }
    }

    private void ShiftBindingAfterDeletion(int index)
    {
        for (int i = 1; i < DataGridManager.DataGrid.Columns.Count - 1; i++)
            ((DataGridTextColumn)DataGridManager.DataGrid.Columns[i]).Binding = new Binding($"Cells[{i}].Value");
    }

    private void ShiftBindingAfterInsertion(int index)
    {
        for (int i = index + 1; i < DataGridManager.DataGrid.Columns.Count; i++)
            ((DataGridTextColumn)DataGridManager.DataGrid.Columns[i]).Binding = new Binding($"Cells[{i}].Value");
    }

    private void StartEditingRecord(RecordModel recordToEdit)
    {
        Debug.WriteLine("editing new record started");
        if (DataGridManager.GetNumberOfColumns() < 2)
            return;

        int columnIndexToEdit = DataGridManager.GetColumnIdByDisplayIndex(1);

        if (columnIndexToEdit > 0)
        {
            _collectionFile.DataGrid.CurrentCell =
                new DataGridCellInfo(recordToEdit, _collectionFile.DataGrid.Columns[columnIndexToEdit]);
            _collectionFile.DataGrid.BeginEdit();
        }
    }
}