using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.ManagingDataGrid;

public class ColumnInformation : INotifyPropertyChanged
{
    private CellDataType _cellDataType;
    private DataGridTextColumn _dataGridTextColumn;
    private CellDataType _selectedCellDataType;

    public ColumnInformation(DataGridTextColumn dataGridTextColumn, CellDataType cellDataType,
        DataGridManager dataGridManager)
    {
        _dataGridTextColumn = dataGridTextColumn;
        _cellDataType = cellDataType;
        _selectedCellDataType = cellDataType;
        DataGridManager = dataGridManager;
        UniqueId = Guid.NewGuid();
    }

    public DataGridManager DataGridManager { get; }

    public bool IsGenerated { get; init; }

    public DataGridTextColumn DataGridTextColumn
    {
        get => _dataGridTextColumn;
        set
        {
            _dataGridTextColumn = value;
            OnPropertyChanged();
        }
    }

    public CellDataType CellDataType
    {
        get => _cellDataType;
        set
        {
            if (!IsGenerated && _cellDataType != value)
            {
                _cellDataType = value;
                SelectedCellDataType = _cellDataType;
                OnPropertyChanged();
            }
        }
    }

    public string Header => DataGridTextColumn.Header?.ToString() ?? string.Empty;
    public string DisplayText => $"{Header} - {CellDataType}";

    public CellDataType SelectedCellDataType
    {
        get => _selectedCellDataType;
        set
        {
            if (!IsGenerated && _selectedCellDataType != value)
            {
                _selectedCellDataType = value;
                OnPropertyChanged();
            }
        }
    }

    public Guid UniqueId { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public override string ToString()
    {
        return $"{DataGridTextColumn.Header} - {CellDataType}";
    }
}