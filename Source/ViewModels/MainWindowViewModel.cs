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

    public string ProgramVersion => ProgramInformation.DisplayVersion;
    public string InstalledVersion => ProgramInformation.Version;
    public string ProgramName => ProgramInformation.Name;
    public string ProgramCopyright => ProgramInformation.Copyright;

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