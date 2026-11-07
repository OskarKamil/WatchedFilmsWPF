using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Data;
using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.ManagingDataGrid;

public class DataGridManager(DataGrid dataGrid, ObservableCollection<RecordModel> records)
    : INotifyPropertyChanged
{
    public IEnumerable<CellDataType> AllDataTypes => Enum.GetValues<CellDataType>();
    public ObservableCollection<ColumnInformation> ColumnsAndDataTypes { get; } = new(); //here?
    public DataGrid DataGrid { get; set; } = dataGrid;
    private ObservableCollection<RecordModel> Records { get; } = records;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Raised when column structure, name or data type changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    ///     Adds a new text column to the managed <see cref="DataGrid" /> with the given header.
    ///     The column's data type is set to the default type (<see cref="CellDataType.String" />).
    /// </summary>
    /// <param name="header">The displayed header for the new column.</param>
    /// <returns>The created <see cref="DataGridTextColumn" /> instance.</returns>
    public DataGridTextColumn AddColumn(string? header)
    {
        DataGridTextColumn newColumn = new DataGridTextColumn { Header = header };
        DataGrid.Columns.Add(newColumn);
        ColumnsAndDataTypes.Add(new ColumnInformation(newColumn, CellDataType.String, this));
        OnChanged();
        return newColumn;
    }

    /// <summary>
    ///     Inserts a new text column at the specified index in the managed <see cref="DataGrid" />.
    ///     The inserted column's data type is set to the default type (<see cref="CellDataType.String" />).
    /// </summary>
    /// <param name="index">Zero-based index at which to insert the new column.</param>
    /// <param name="header">The displayed header for the new column.</param>
    /// <returns>A <see cref="ColumnInformation" /> describing the newly created column and its data type.</returns>
    public ColumnInformation AddColumnAtIndex(int index, string header)
    {
        var newColumn = new DataGridTextColumn { Header = header };
        DataGrid.Columns.Insert(index, newColumn);
        var newColumnInformation = new ColumnInformation(newColumn, CellDataType.String, this);
        ColumnsAndDataTypes.Insert(index, newColumnInformation);
        OnChanged();
        return newColumnInformation;
    }

    public void BuildColumnsFromList(List<DataGridTextColumn> columns)
    {
        // Ensure the DataGrid has no pre-existing columns
        DataGrid.Columns.Clear();
        ColumnsAndDataTypes.Clear();

        for (int i = 0; i < columns.Count; i++)
        {
            var dataGridColumn = AddColumn(columns[i].Header.ToString());
            dataGridColumn.Binding = new Binding($"Cells[{i}].Value");
        }
    }

    public void ChangeColumnDataType(ColumnInformation column, CellDataType cellDataType)
    {
        int columnIndex = ColumnsAndDataTypes.IndexOf(column);
        if (columnIndex == -1 || column.CellDataType == cellDataType)
            return;

        column.CellDataType = cellDataType;

        foreach (var record in Records)
            if (columnIndex < record.Cells.Count)
                record.Cells[columnIndex].CellDataType = cellDataType;

        OnChanged();
    }

    public void ChangeDataTypeAllColumns(CellDataType newType)
    {
        foreach (ColumnInformation column in ColumnsAndDataTypes) ChangeColumnDataType(column, newType);
    }

    public void ChangeDataTypeOfColumn(int columnIndex, CellDataType cellDataType)
    {
        ChangeColumnDataType(ColumnsAndDataTypes[columnIndex], cellDataType);
    }

    public void ChangeDataTypeOfColumn(ColumnInformation columnInformation, CellDataType cellDataType)
    {
        int index = ColumnsAndDataTypes.IndexOf(columnInformation);
        if (index != -1) ChangeColumnDataType(ColumnsAndDataTypes[index], cellDataType);
    }

    public DataGridColumn? GetColumnByDisplayIndex(int columnDisplayIndex)
    {
        return DataGrid.Columns.FirstOrDefault(col => col.DisplayIndex == columnDisplayIndex);
    }

    public int GetColumnIdByDisplayIndex(int columnDisplayIndex)
    {
        var column = DataGrid.Columns.FirstOrDefault(col => col.DisplayIndex == columnDisplayIndex);
        return column != null ? DataGrid.Columns.IndexOf(column) : -1;
    }

    public int GetIdOfColumnByHeader(string header)
    {
        int columnIndex = -1;
        for (int i = 0; i < DataGrid.Columns.Count; i++)
            if (DataGrid.Columns[i].Header.ToString()?.ToLower() == header.ToLower())
            {
                columnIndex = i;
                break;
            }

        return columnIndex;
    }

    public int GetNumberOfColumns()
    {
        return DataGrid.Columns.Count;
    }

    public void MakeAllColumnsStringDebug()
    {
        foreach (ColumnInformation column in ColumnsAndDataTypes) ChangeColumnDataType(column, CellDataType.String);
    }

    public void RemoveColumnAt(int columnIndex)
    {
        if (columnIndex >= 0 && columnIndex < DataGrid.Columns.Count)
        {
            DataGrid.Columns.RemoveAt(columnIndex);
            ColumnsAndDataTypes.RemoveAt(columnIndex);
            OnChanged();
        }
    }

    public void RenameColumnAt(int columnIndex, string header)
    {
        string oldHeader = DataGrid.Columns[columnIndex].Header?.ToString() ?? string.Empty;
        if (string.Equals(oldHeader, header, StringComparison.Ordinal))
            return;

        DataGrid.Columns[columnIndex].Header = header;
        ColumnsAndDataTypes[columnIndex].DataGridTextColumn.Header = header;
        ColumnsAndDataTypes[columnIndex].OnPropertyChanged(nameof(ColumnInformation.DisplayText));
        OnChanged();
    }

    public void ResetToDefault()
    {
        for (int i = 0; i < DataGrid.Columns.Count; i++)
        {
            DataGrid.Columns[i].DisplayIndex = i;
            DataGrid.Columns[i].Width = new DataGridLength(1, DataGridLengthUnitType.Auto);
        }
    }

    protected void OnPropertyChanged([CallerMemberName] string propertyName = "")
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void OnChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }
}