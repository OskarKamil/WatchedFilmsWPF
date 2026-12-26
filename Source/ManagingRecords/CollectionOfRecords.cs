using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WatchedFilmsTracker.Source.ManagingDataGrid;
using WatchedFilmsTracker.Source.Models;
using WatchedFilmsTracker.Source.Views;

namespace WatchedFilmsTracker.Source.ManagingRecords;

internal sealed record DateFormatChange(
    string OldFormat,
    string NewFormat,
    IReadOnlyList<(Cell Cell, string NewValue)> Dates,
    int Unmatched);

/// <summary>
///     Represents a collection of record models bound to a DataGrid.
///     This class manages creation, insertion and manipulation of records
///     and coordinates updates with the associated <see cref="CollectionFile" /> and <see cref="DataGridManager" />.
/// </summary>
public class CollectionOfRecords
{
    private readonly CollectionFile _collectionFile;
    private readonly HashSet<RecordModel> _subscribedRecords = new();

    private int _changeDeferralDepth;
    private bool _hasDeferredChange;
    private bool _restoringColumns;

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

    // Keep the live column identity through renames, duplicate headers and display reordering.
    public ColumnInformation? DefaultDateColumn { get; private set; }

    /// <summary>
    ///     Raised when a record is added, removed or reordered, when a cell value changes,
    ///     or when the persisted column structure changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Copies the datasource in storage order, independent of filtering and visual column order.</summary>
    public CollectionDataSnapshot CreateSnapshot()
    {
        var columns = DataGridManager.ColumnsAndDataTypes;
        return new CollectionDataSnapshot(
            columns.Select(column => column.DataGridTextColumn.Header?.ToString() ?? string.Empty),
            ObservableCollectionOfRecords.Select(record => record.Cells.Select(cell => cell.Value)),
            Enumerable.Range(0, columns.Count).Where(index => columns[index].IsGenerated));
    }

    private RecordModel CreateRecord(IReadOnlyList<string> values)
    {
        List<Cell> cells = new(DataGridManager.ColumnsAndDataTypes.Count);
        int valueIndex = 0;
        foreach (var column in DataGridManager.ColumnsAndDataTypes)
        {
            string value = column.IsGenerated
                ? (ObservableCollectionOfRecords.Count + 1).ToString()
                : valueIndex < values.Count
                    ? values[valueIndex++]
                    : string.Empty;
            cells.Add(new Cell(value, column.CellDataType) { DateSettings = _collectionFile.Metadata.DateSettings });
        }

        return new RecordModel(cells);
    }

    public void AddEmptyRecordToList()
    {
        RecordModel newRecord = CreateRecord([]);

        var metadata = _collectionFile.Metadata;
        if (metadata.StoreInJson && metadata.DateSettings.DefaultDateIsToday && DefaultDateColumn != null)
        {
            int index = DataGridManager.ColumnsAndDataTypes.IndexOf(DefaultDateColumn);
            newRecord.Cells[index].Value = metadata.DateSettings.FormatDate(DateTime.Today);
        }

        ObservableCollectionOfRecords.Add(newRecord);
        _collectionFile.DataGrid.SelectedCells.Clear();
        _collectionFile.DataGrid.SelectedItem = newRecord;
        _collectionFile.DataGrid.ScrollIntoView(_collectionFile.DataGrid.SelectedItem);

        StartEditingRecord(newRecord);
    }

    public void AddRecordFromText(string text, string delimiter)
    {
        ObservableCollectionOfRecords.Add(CreateRecord(text.Split(delimiter)));
    }

    public void AddRecordFromStringList(List<string> list, string delimiter)
    {
        ObservableCollectionOfRecords.Add(CreateRecord(list));
    }

    /// <summary>
    ///     Creates a DataGridTextColumn with header `#` at index 0.
    /// </summary>
    public DataGridTextColumn CreateColumnWithIds()
    {
        var existing = DataGridManager.ColumnsAndDataTypes.FirstOrDefault(column => column.IsGenerated);
        if (existing != null)
            return existing.DataGridTextColumn;

        BeginChangeDeferral();
        try
        {
            var newColumnInformation = CreateNewColumnAtIndex(0, "#", CellDataType.Number, true);
            var newColumn = newColumnInformation.DataGridTextColumn;
            newColumn.DisplayIndex = 0;
            // Keep other columns from being dragged ahead of the row numbers.
            DataGridManager.DataGrid.FrozenColumnCount = 1;

            RenumberRowsFrom(0);
            return newColumn;
        }
        finally
        {
            EndChangeDeferral();
        }
    }

    public void CreateDefaultColumnsForCommonCollectionType()
    {
        ReplaceContents(_collectionFile.CommonCollectionType!.DefaultColumnHeaders, []);
    }

    public DataGridTextColumn CreateNewColumn(string columnHeader)
    {
        return CreateNewColumnAtIndex(DataGridManager.GetNumberOfColumns(), columnHeader).DataGridTextColumn;
    }

    public ColumnInformation CreateNewColumnAtIndex(int index, string columnHeader,
        CellDataType cellDataType = CellDataType.String, bool isGenerated = false)
    {
        BeginChangeDeferral();
        try
        {
            ColumnInformation column = DataGridManager.AddColumnAtIndex(index, columnHeader, cellDataType, isGenerated);
            foreach (var recordModel in ObservableCollectionOfRecords)
            {
                recordModel.InsertNewCellAt(index);
                recordModel.Cells[index].CellDataType = cellDataType;
                recordModel.Cells[index].DateSettings = _collectionFile.Metadata.DateSettings;
            }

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
        if (!DataGridManager.CanEditColumn(columnId))
            return;

        BeginChangeDeferral();
        try
        {
            foreach (RecordModel recordModel in ObservableCollectionOfRecords) recordModel.Cells.RemoveAt(columnId);

            DataGridManager.RemoveColumnAt(columnId);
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
            ObservableCollectionOfRecords.RemoveAt(selectedIndex);
            RenumberRowsFrom(selectedIndex);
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
        DeleteColumnAt(DataGridManager.SelectedEditableColumnIndex);
    }

    public void PopulateListWithData(List<List<string>> list, string delimiter)
    {
        foreach (var record in list) AddRecordFromStringList(record, delimiter);
    }

    internal void ReplaceContents(IEnumerable<string> headers, IEnumerable<IReadOnlyList<string>> records)
    {
        BeginChangeDeferral();
        _restoringColumns = true;
        try
        {
            ObservableCollectionOfRecords.Clear();
            DataGridManager.BuildColumnsFromList(headers);
            CreateColumnWithIds();
            RestoreColumnSettings();
            foreach (var row in records)
                ObservableCollectionOfRecords.Add(CreateRecord(row));
        }
        finally
        {
            _restoringColumns = false;
            EndChangeDeferral();
        }
    }

    private void RestoreColumnSettings()
    {
        DefaultDateColumn = null;
        var saved = _collectionFile.Metadata.ColumnSettings;
        var columns = DataGridManager.ColumnsAndDataTypes.Where(column => !column.IsGenerated);
        if (saved == null)
        {
            // Built-in templates and older files have no saved schema. Never guess between candidates.
            var candidates = columns.Where(column => CommonCollections.IsDefaultDateHeader(column.Header)).ToList();
            foreach (var column in candidates)
                column.CellDataType = CellDataType.Date;
            if (candidates.Count == 1)
                DefaultDateColumn = candidates[0];
        }
        else
        {
            // Match by header and occurrence, so an external CSV reorder cannot redirect today's date.
            var settings = saved.Where(item => item?.Header != null)
                .GroupBy(item => item.Header)
                .ToDictionary(group => group.Key, group => new Queue<ColumnSettings>(group));
            foreach (var column in columns)
            {
                if (!settings.TryGetValue(column.Header, out var matches) || !matches.TryDequeue(out var item) ||
                    !Enum.TryParse(item.DataType, true, out CellDataType type) || !Enum.IsDefined(type))
                    continue;

                column.CellDataType = type;
                if (item.IsDefaultDateColumn && type == CellDataType.Date)
                    DefaultDateColumn ??= column;
            }
        }

        CaptureColumnSettings();
    }

    public void SetDefaultDateColumn(ColumnInformation? column)
    {
        if (column == DefaultDateColumn || (column != null &&
                                            (column.IsGenerated ||
                                             !DataGridManager.ColumnsAndDataTypes.Contains(column))))
            return;

        DefaultDateColumn = column;
        if (column != null && column.CellDataType != CellDataType.Date)
        {
            DataGridManager.ChangeColumnDataType(column, CellDataType.Date);
        }
        else
        {
            CaptureColumnSettings();
            _collectionFile.NotifyMetadataChanged();
        }
    }

    internal DateFormatChange PreviewDateFormatChange(string format)
    {
        var current = _collectionFile.Metadata.DateSettings;
        var target = new DateSettings { Format = format };
        List<(Cell, string)> dates = [];
        int unmatched = 0;

        // The grid view may be filtered. Read every live record using the original format.
        foreach (var record in ObservableCollectionOfRecords)
        foreach (var cell in record.Cells)
        {
            if (cell.CellDataType != CellDataType.Date || string.IsNullOrWhiteSpace(cell.Value))
                continue;

            if (current.ParseDate(cell.Value) is DateTime date)
                dates.Add((cell, target.FormatDate(date)));
            else
                unmatched++;
        }

        return new DateFormatChange(current.Format, target.Format, dates, unmatched);
    }

    internal void ApplyDateFormatChange(DateFormatChange change, bool convertDates)
    {
        BeginChangeDeferral();
        try
        {
            if (convertDates)
                foreach (var (cell, newValue) in change.Dates)
                    cell.Value = newValue;

            _collectionFile.Metadata.DateSettings.Format = change.NewFormat;
        }
        finally
        {
            EndChangeDeferral();
        }

        DataGridManager.RefreshSort();
        _collectionFile.NotifyMetadataChanged();
    }

    private void CaptureColumnSettings()
    {
        var columns = DataGridManager.ColumnsAndDataTypes;
        if (DefaultDateColumn?.CellDataType != CellDataType.Date || !columns.Contains(DefaultDateColumn))
        {
            DefaultDateColumn = null;
            _collectionFile.Metadata.DateSettings.DefaultDateIsToday = false;
        }

        _collectionFile.Metadata.ColumnSettings = columns.Where(column => !column.IsGenerated)
            .Select(column =>
                new ColumnSettings(column.Header, column.CellDataType.ToString(), column == DefaultDateColumn))
            .ToList();
    }

    private void RenumberRowsFrom(int startIndex)
    {
        var columns = DataGridManager.ColumnsAndDataTypes;
        var rowNumbers = columns.FirstOrDefault(column => column.IsGenerated);
        if (rowNumbers == null)
            return;

        int index = columns.IndexOf(rowNumbers);
        for (int i = startIndex; i < ObservableCollectionOfRecords.Count; i++)
            ObservableCollectionOfRecords[i].Cells[index].Value = (i + 1).ToString();
    }

    internal void RenameColumn()
    {
        int columnId = DataGridManager.SelectedEditableColumnIndex;
        if (columnId < 0)
            return;

        var renameColumnDialog = new RenameColumnDialog
        {
            NewColumnName = DataGridManager.DataGrid.Columns[columnId].Header?.ToString() ?? string.Empty,
            Owner = Application.Current.MainWindow
        };
        renameColumnDialog.ShowDialog();
        if (renameColumnDialog.Result == RenameColumnDialog.CustomDialogResult.Confirm)
            DataGridManager.RenameColumnAt(columnId, renameColumnDialog.NewColumnName);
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
        if (!_restoringColumns)
        {
            CaptureColumnSettings();
            _collectionFile.NotifyMetadataChanged();
        }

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