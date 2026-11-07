using System.Collections.ObjectModel;
using System.Reflection;
using System.Windows.Controls;
using WatchedFilmsTracker.Source.ManagingRecords;

namespace WatchedFilmsTracker.Source.Managers;

internal class SearchManager
{
    private readonly CollectionFile collectionFile;
    private readonly string defaultSearchText;
    private readonly DataGrid filmsGrid;
    private readonly TextBox searchTextBox;

    public SearchManager(CollectionFile fileManager, TextBox searchTextBox, DataGrid filmsGrid)
    {
        collectionFile = fileManager;
        this.searchTextBox = searchTextBox;
        this.filmsGrid = filmsGrid;
        defaultSearchText = searchTextBox.Text;

        collectionFile.ContentChanged += CollectionFileContentChanged;
    }

    public void SearchFilms()
    {
        string searchPhrase = searchTextBox.Text.Trim();

        if (string.IsNullOrEmpty(searchPhrase) || searchTextBox.Text == defaultSearchText)
        {
            filmsGrid.ItemsSource = collectionFile.GetObservableCollectionOfRecords();
            return;
        }

        var filteredList = new ObservableCollection<RecordModel>();

        foreach (var filmRecord in collectionFile.GetObservableCollectionOfRecords())
        {
            var properties = filmRecord.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
            bool marchFound = properties.Any(property =>
            {
                var value = property.GetValue(filmRecord);

                //todo maybe don't ignore?
                if (property.Name == "WatchDate") // ignored search columns
                    return false;
                return value != null && value.ToString()!.ToLowerInvariant().Contains(searchPhrase.ToLowerInvariant());
            });
            if (marchFound) filteredList.Add(filmRecord);
        }

        filmsGrid.ItemsSource = filteredList;
    }

    private void CollectionFileContentChanged(object? sender, EventArgs e)
    {
        SearchFilms();
    }
}