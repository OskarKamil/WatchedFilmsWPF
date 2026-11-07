using System.ComponentModel;
using System.Globalization;
using static WatchedFilmsTracker.Source.ManagingRecords.CellDataType;

namespace WatchedFilmsTracker.Source.ManagingRecords;

public sealed class Cell : INotifyPropertyChanged
{
    private bool _isValid;
    private string _value = string.Empty;

    public Cell(string value)
    {
        CellDataType = CellDataType.String;
        Value = value;
        Validate();
    }

    public Cell(string value, CellDataType datatype)
    {
        CellDataType = datatype;
        Value = value;
        Validate();
    }

    public object ComparableValue
    {
        get
        {
            return CellDataType switch
            {
                Number => int.TryParse(Value, out var number) ? number : Value,
                Date => DateTime.TryParseExact(Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None,
                    out var date)
                    ? date
                    : Value,
                _ => Value
            };
        }
    }

    public CellDataType CellDataType { get; set; }

    public bool IsValid
    {
        get => _isValid;
        private set
        {
            if (_isValid != value)
            {
                _isValid = value;
                OnPropertyChanged(nameof(IsValid));
            }
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            if (_value != value)
            {
                _value = value;
                OnPropertyChanged(nameof(Value));
                Validate();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void Validate()
    {
        //todo: implement validation logic based on CellDataType and set IsValid accordingly
        // IsValid = FilmRecordPropertyValidator.Validate(Column.Header, Value);
    }
}