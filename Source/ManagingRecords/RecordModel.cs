using System.ComponentModel;

namespace WatchedFilmsTracker.Source.ManagingRecords;

public class RecordModel : INotifyPropertyChanged
{
    public RecordModel(List<Cell>? cells)
    {
        Cells = cells ?? new List<Cell>();

        foreach (Cell cell in Cells)
            cell.PropertyChanged += Cell_PropertyChanged;
    }

    public List<Cell> Cells { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? CellValueChanged;

    public void AddNewCell(CellDataType cellDataType)
    {
        var newCell = new Cell(string.Empty) { CellDataType = cellDataType };
        Cells.Add(newCell);
        newCell.PropertyChanged += Cell_PropertyChanged;
        OnPropertyChanged(nameof(Cells));
    }

    public void AddNewCell(string text)
    {
        Cell newCell = new Cell(text);
        Cells.Add(newCell);
        newCell.PropertyChanged += Cell_PropertyChanged;
        OnPropertyChanged(nameof(Cells));
    }

    public void InsertNewCellAt(int index)
    {
        if (index < 0 || index > Cells.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        Cell newCell = new Cell(string.Empty);
        Cells.Insert(index, newCell);
        newCell.PropertyChanged += Cell_PropertyChanged;
        OnPropertyChanged(nameof(Cells));
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Cell && e.PropertyName == nameof(Cell.Value))
            CellValueChanged?.Invoke(this, EventArgs.Empty);
    }
}