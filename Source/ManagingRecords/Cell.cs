using System.ComponentModel;
using System.Globalization;
using WatchedFilmsTracker.Source.Models;
using static WatchedFilmsTracker.Source.ManagingRecords.CellDataType;

namespace WatchedFilmsTracker.Source.ManagingRecords;

public sealed class Cell : INotifyPropertyChanged
{
    private static readonly DateSettings DefaultDates = new();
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

    internal DateSettings DateSettings { get; set; } = DefaultDates;

    // A typed column must never mix dates or numbers with strings in WPF's comparer.
    public object? ComparableValue
    {
        get
        {
            return CellDataType switch
            {
                Number => decimal.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    ? number
                    : null,
                Date => DateSettings.ParseDate(Value),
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