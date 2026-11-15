using System.ComponentModel;

namespace WatchedFilmsTracker.Source.ViewModels;

public class MainWindowViewModel : INotifyPropertyChanged
{
    private CollectionActionState _collectionActions = new();
    private int _totalFilmsWatched;

    public CollectionActionState CollectionActions
    {
        get => _collectionActions;
        internal set
        {
            if (_collectionActions == value)
                return;

            _collectionActions = value;
            OnPropertyChanged(nameof(CollectionActions));
        }
    }

    public string ProgramVersion => ProgramInformation.VERSION;
    public string ProgramName => ProgramInformation.PROGRAM_NAME;
    public string ProgramCopyright => ProgramInformation.COPYRIGHT;

    public int TotalFilmsWatched
    {
        get => _totalFilmsWatched;
        set
        {
            if (_totalFilmsWatched != value)
            {
                _totalFilmsWatched = value;
                OnPropertyChanged(nameof(TotalFilmsWatched));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}