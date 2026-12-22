using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
using WatchedFilmsTracker.Source.BackgroundServices;
using WatchedFilmsTracker.Source.Managers;
using WatchedFilmsTracker.Source.ManagingDataGrid;
using WatchedFilmsTracker.Source.ManagingRecords;
using WatchedFilmsTracker.Source.Models;
using WatchedFilmsTracker.Source.ViewModels;

namespace WatchedFilmsTracker.Source.Views;

public partial class MainWindow : Window
{
    private readonly HashSet<CollectionFile> _observedCollections = new();
    private readonly MainWindowViewModel _viewModel;
    private bool _isApplyingSettings = true;
    private bool _isCheckingForExit;
    private bool _isUpdatingFileInformation;

    public MainWindow()
    {
        //General GUI adjustments
        InitializeComponent(); // must be first line always
#if DEBUG
        DebugButtonsPanel.Visibility = Visibility.Visible;
        UpdateSimulationPanel.Visibility = Visibility.Visible;
        SimulateStableButton.Click += async (_, _) => await SimulateUpdateAsync(true);
        SimulateBetaButton.Click += async (_, _) => await SimulateUpdateAsync(beta: true);
        SimulateBothButton.Click += async (_, _) => await SimulateUpdateAsync(true, true);
#endif
        _viewModel = new MainWindowViewModel();
        DataContext = _viewModel;

        Closing += MainWindow_Closing; // override closing window

        NewFileActionPrepareContextMenu();
        DelimiterComboBox.ItemsSource = DelimiterOptions.All;
        DateFormatComboBox.ItemsSource = DateSettings.Formats.Select(format => new
        {
            Format = format,
            Example = $"{format}   ({DateSettings.Example(format)})"
        }).ToList();

        //SETTINGS
        SettingsManager.LoadDefaultSettings();
        SettingsManager.LoadSettingsFromConfigFile();
        ApplyUserSettingsToTheProgram(); // window size, position, last path, other settings

        //CHECK UPDATE ON STARTUP
        if (SettingsManager.CheckUpdateOnStartup)
            _ = CheckForUpdatesAsync(CheckForUpdateService.CheckAsync, false);

        //LOCAL FILES SERVICE
        // localFilmsFilesService = new LocalFilmsFilesService(collectionFile);
        // LocalFilmsFilesService.CreateMyDataFolderIfNotExist();

        //TABCONTROL
        OpenedFilesManager.TabControl = TabControlMainWindow;
        TabControlMainWindow.ItemsSource = OpenedFilesManager.TabsOfOpenedFiles;

        TabControlMainWindow.SelectionChanged += (s, e) =>
        {
            if (!ReferenceEquals(e.Source, TabControlMainWindow))
                return;

            UpdateCurrentCollectionUi();
        };

        OpenedFilesManager.OpenedFiles.CollectionChanged += OpenedCollectionsChanged;
        RefreshOpenedCollections();

        RestorePreviousSession();
        UpdateCurrentCollectionUi();
        if (SettingsManager.SelectedSidebarTab == SidebarTab.FilePreferences && FilePreferencesTab.IsEnabled)
            FilePreferencesTab.IsSelected = true;
    }

    public event EventHandler FileOpened;

    /// <summary>
    ///     This method is used in RadioButton_Checked to find what ColumnInfo nested object the control belongs to.
    /// </summary>
    /// <typeparam name="T">Searched dependency panel</typeparam>
    /// <param name="current">type of control</param>
    /// <returns></returns>
    public static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T)
                return (T)current;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>
    ///     Selects each column's RadioButton to the corresponding CellDataType of the ColumnInformation.
    /// </summary>
    public void ApplyColumnsDataTypesToRadioButtons()
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() == null) return;
        var manager = GetCurrentlyOpenedTabWorkingTextFile().GetDataGridManager();
        foreach (var column in manager.ColumnsAndDataTypes) column.SelectedCellDataType = column.CellDataType;
    }

    public void ButtonDeleteRecord_Click(object sender, RoutedEventArgs e) // RemoveRecord, DeleteRecord
    {
        CollectionFile? collectionFile = GetCurrentlyOpenedTabWorkingTextFile();
        if (collectionFile?.HasSelectedCells() == true &&
            collectionFile.DataGrid.SelectedCells[0].Item is RecordModel selected)
            collectionFile.CollectionOfRecords.DeleteRecordFromList(selected);
    }

    public CollectionFile CurrentWorkingFile()
    {
        return OpenedFilesManager.CurrentlyOpenedCollectionFile();
    }

    public CollectionFile GetCurrentlyOpenedTabWorkingTextFile()
    {
        return OpenedFilesManager.CurrentlyOpenedCollectionFile();
    }

    public void UpdateDataContextForCurrentlyOpenedTabWorkingTextFile()
    {
        CollectionFile? currentlyOpened = OpenedFilesManager.CurrentlyOpenedCollectionFile();
        ItemsColumnsDataTypes.DataContext = currentlyOpened?.CollectionOfRecords.DataGridManager;
        CollectionStatisticsPanel.ShowCollection(currentlyOpened);
    }

    private void UpdateCurrentCollectionUi()
    {
        ApplySearchFilter();
        UpdateDataContextForCurrentlyOpenedTabWorkingTextFile();
        UpdateCollectionActions(GetCurrentlyOpenedTabWorkingTextFile());
        UpdateStageTitle();
        UpdateFileInformation();
    }

    protected override void OnClosed(EventArgs e)
    {
        OpenedFilesManager.OpenedFiles.CollectionChanged -= OpenedCollectionsChanged;
        foreach (CollectionFile collection in _observedCollections)
            UnsubscribeFromCollection(collection);
        _observedCollections.Clear();

        if (ReferenceEquals(OpenedFilesManager.TabControl, TabControlMainWindow))
            OpenedFilesManager.TabControl = null;

        base.OnClosed(e);
    }

    public void UpdateStageTitle()
    {
        CollectionFile? collectionFile = GetCurrentlyOpenedTabWorkingTextFile();
        Title = collectionFile == null
            ? ProgramInformation.Name
            : $"{(collectionFile.HasUnsavedChanges ? "*" : string.Empty)}{(string.IsNullOrEmpty(collectionFile.Filepath) ? "New File" : collectionFile.Filepath)} - {ProgramInformation.Name}";
    }

    public Task UpdateStatistics()
    {
        return CollectionStatisticsPanel.RefreshAsync();
    }

    private void AboutButton(object sender, RoutedEventArgs e)
    {
        Debug.WriteLine("About dialog opened");
        AboutWindow aboutWindow = new AboutWindow();
        aboutWindow.Owner = this; // Set the owner window to enable modal behavior
        aboutWindow.ShowDialog();
    }

    private void ApplyChangesClick(object sender, RoutedEventArgs e)
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is not { Metadata.StoreInJson: true } collection) return;
        var manager = collection.GetDataGridManager();
        foreach (var column in manager.ColumnsAndDataTypes)
            manager.ChangeColumnDataType(column, column.SelectedCellDataType);
    }

    private void ApplyUserSettingsToTheProgram()
    {
        autosaveBox.IsChecked = SettingsManager.AutoSave;
        FileSnapshotsCheckBox.IsChecked = SettingsManager.FileSnapshotsEnabled;
        SnapshotsPerFileTextBox.Text = SettingsManager.SnapshotsPerFile.ToString(CultureInfo.InvariantCulture);
        checkboxCheckForUpdatesStartup.IsChecked = SettingsManager.CheckUpdateOnStartup;
        checkboxScrollLastPosition.IsChecked = SettingsManager.ScrollLastPosition;
        checkboxReopenLastFiles.IsChecked = SettingsManager.RestorePreviousSession;
        JsonForNewFilesYesRadioButton.IsChecked = SettingsManager.JsonForNewFiles == NewFileJsonPreference.Yes;
        JsonForNewFilesNoRadioButton.IsChecked = SettingsManager.JsonForNewFiles == NewFileJsonPreference.No;
        JsonForNewFilesAskRadioButton.IsChecked = SettingsManager.JsonForNewFiles == NewFileJsonPreference.AskEachTime;
        Left = SettingsManager.WindowLeft;
        Top = SettingsManager.WindowTop;
        Width = SettingsManager.WindowWidth;
        Height = SettingsManager.WindowHeight;
        SidebarTabs.SelectedValue = SettingsManager.SelectedSidebarTab == SidebarTab.FilePreferences &&
                                    !FilePreferencesTab.IsEnabled
            ? SidebarTab.FileInformation
            : SettingsManager.SelectedSidebarTab;
        CollectionStatisticsExpander.IsExpanded = SettingsManager.CollectionStatisticsExpanded;
        _isApplyingSettings = false;
    }

    private void DelimiterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingFileInformation && DelimiterComboBox.SelectedValue is string delimiter &&
            GetCurrentlyOpenedTabWorkingTextFile() is CollectionFile collectionFile)
            collectionFile.Delimiter = delimiter;
    }

    private void CollectionTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingFileInformation || CollectionTypeComboBox.SelectedItem is not CommonCollectionType type ||
            GetCurrentlyOpenedTabWorkingTextFile() is not { Metadata.StoreInJson: true } collectionFile ||
            collectionFile.CommonCollectionType == type)
            return;

        collectionFile.CommonCollectionType = type;
        collectionFile.NotifyMetadataChanged();
    }

    private void UseJsonCompanionCheckBox_Click(object sender, RoutedEventArgs e)
    {
        CollectionFile? collectionFile = GetCurrentlyOpenedTabWorkingTextFile();
        if (collectionFile == null)
            return;

        try
        {
            bool enable = UseJsonCompanionCheckBox.IsChecked == true;
            if (enable)
            {
                collectionFile.SetCompanionStorage(true);
            }
            else
            {
                JsonCompanionDialog.Choice answer = JsonCompanionDialog.Choice.Secondary;
                if (collectionFile.CompanionFileExists)
                {
                    var dialog = new JsonCompanionDialog(false, collectionFile.CompanionFilePath)
                    {
                        Owner = this
                    };
                    dialog.ShowDialog();
                    answer = dialog.Result;
                }

                if (answer != JsonCompanionDialog.Choice.Cancel)
                    collectionFile.SetCompanionStorage(false, answer == JsonCompanionDialog.Choice.Primary);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not update the JSON companion file: {exception.Message}",
                "JSON companion file", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            // Refresh after cancellation or a failed write as well as successful changes.
            UseJsonCompanionCheckBox.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
            UpdateFileInformation();
        }
    }


    private void ButtonAddColumn_Click(object sender, RoutedEventArgs e)
    {
        OpenedFilesManager.CurrentlyOpenedCollectionFile()?.CollectionOfRecords.CreateNewColumn("Column");
    }

    private void ButtonAddRecord_Click(object sender, RoutedEventArgs e) // AddRecord, NewRecord
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is not CollectionFile collection)
            return;

        // A blank row must be visible for the grid to select it and begin editing.
        searchTextBox.Clear();
        collection.CollectionOfRecords.AddEmptyRecordToList();
    }

    private void ButtonNewFile_Click(object sender, RoutedEventArgs e)
    {
        Button button = sender as Button;
        button.ContextMenu.IsOpen = true;
    }

    private void ButtonOpenFileLocally_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog openFileDialog = new OpenFileDialog();
        openFileDialog.Title = "Open file";
        openFileDialog.Filter = "Text files (*.txt), (*.csv)|*.txt;*.csv";

        string programDirectory = Environment.CurrentDirectory;
        string myDataDirectory = Path.Combine(programDirectory, "MyData");
        if (!Directory.Exists(myDataDirectory)) Directory.CreateDirectory(myDataDirectory);

        openFileDialog.InitialDirectory = myDataDirectory;

        if (openFileDialog.ShowDialog() == true) OpenedFilesManager.CreateNewCollectionFile(openFileDialog.FileName);
    }

    private void CheckBoxAutoSave(object sender, RoutedEventArgs e)
    {
        CheckBox checkBox = (CheckBox)sender;
        SettingsManager.AutoSave = (bool)checkBox.IsChecked;
        checkBox.IsChecked = SettingsManager.AutoSave;
    }

    private void FileSnapshotsCheckBox_Click(object sender, RoutedEventArgs e)
    {
        SettingsManager.FileSnapshotsEnabled = FileSnapshotsCheckBox.IsChecked == true;
    }

    private void SnapshotsPerFileTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Allow clearing the box while typing, but never apply an invalid retention limit.
        if (_isApplyingSettings || SnapshotsPerFileTextBox.Text.Length == 0 ||
            SettingsManager.TrySetSnapshotsPerFile(SnapshotsPerFileTextBox.Text))
            return;

        SnapshotsPerFileTextBox.Text = SettingsManager.SnapshotsPerFile.ToString(CultureInfo.InvariantCulture);
        SnapshotsPerFileTextBox.SelectAll();
    }

    private void SnapshotsPerFileTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SnapshotsPerFileTextBox.Text = SettingsManager.SnapshotsPerFile.ToString(CultureInfo.InvariantCulture);
    }

    private void CheckBoxDefaultDate(object sender, RoutedEventArgs e)
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is not
            { Metadata.StoreInJson: true, CollectionOfRecords.DefaultDateColumn: not null } file)
            return;

        file.Metadata.DateSettings.DefaultDateIsToday = defaultDateBox.IsChecked == true;
        file.NotifyMetadataChanged();
    }

    private void DateFormatComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingFileInformation || DateFormatComboBox.SelectedValue is not string format ||
            GetCurrentlyOpenedTabWorkingTextFile() is not { Metadata.StoreInJson: true } file ||
            file.Metadata.DateSettings.Format == format)
            return;

        if (!file.DataGrid.CommitEdit(DataGridEditingUnit.Cell, true) ||
            !file.DataGrid.CommitEdit(DataGridEditingUnit.Row, true))
        {
            UpdateFileInformation();
            return;
        }

        var change = file.CollectionOfRecords.PreviewDateFormatChange(format);
        bool convertDates = false;
        if (change.Dates.Count > 0 || change.Unmatched > 0)
        {
            DateFormatComboBox.IsDropDownOpen = false;
            var dialog = new DateFormatDialog(change) { Owner = this };
            if (dialog.ShowDialog() != true)
            {
                UpdateFileInformation();
                return;
            }

            convertDates = dialog.ConvertDates;
        }

        file.CollectionOfRecords.ApplyDateFormatChange(change, convertDates);
    }

    private void DateColumnComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingFileInformation && DateColumnComboBox.SelectedItem is DateColumnChoice choice &&
            GetCurrentlyOpenedTabWorkingTextFile() is { Metadata.StoreInJson: true } file)
            file.CollectionOfRecords.SetDefaultDateColumn(choice.Column);
    }

    private void CheckBoxLastFilmPosition(object sender, RoutedEventArgs e)
    {
        CheckBox checkBox = (CheckBox)sender;
        SettingsManager.ScrollLastPosition = (bool)checkBox.IsChecked;
        checkBox.IsChecked = SettingsManager.ScrollLastPosition;
    }

    private void CheckBoxReopenFilesLastSession(object sender, RoutedEventArgs e)
    {
        SettingsManager.RestorePreviousSession = checkboxReopenLastFiles.IsChecked == true;
    }

    private void JsonForNewFilesPreference_Click(object sender, RoutedEventArgs e)
    {
        if (_isApplyingSettings)
            return;

        SettingsManager.JsonForNewFiles = JsonForNewFilesYesRadioButton.IsChecked == true
            ? NewFileJsonPreference.Yes
            : JsonForNewFilesNoRadioButton.IsChecked == true
                ? NewFileJsonPreference.No
                : NewFileJsonPreference.AskEachTime;
    }

    private void CheckBoxUpdateStartup(object sender, RoutedEventArgs e)
    {
        SettingsManager.CheckUpdateOnStartup = checkboxCheckForUpdatesStartup.IsChecked == true;
    }

    private void ClearAll(object sender, RoutedEventArgs e)
    {
        CollectionFile? collection = GetCurrentlyOpenedTabWorkingTextFile();
        if (collection?.HasAtLeastOneRecord() != true)
            return;

        MessageBoxResult result = MessageBox.Show(this, "Delete all records in the current collection?",
            "Clear all", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result == MessageBoxResult.Yes)
            collection.CollectionOfRecords.DeleteAllRecords();
    }

    private void DEBUG_MakeAllColumnsText(object sender, RoutedEventArgs e)
    {
        var workingFile = OpenedFilesManager.CurrentlyOpenedCollectionFile();

        if (workingFile == null)
            return;

        workingFile.GetDataGridManager().ChangeDataTypeAllColumns(CellDataType.String);

        ApplyColumnsDataTypesToRadioButtons();
        Debug.WriteLine("All columns changed to text");
    }

    private void DEBUG_PrintCellsDataTypes(object sender, RoutedEventArgs e)
    {
        var workingFile = OpenedFilesManager.CurrentlyOpenedCollectionFile();

        if (workingFile == null)
            return;

        var collection = workingFile.CollectionOfRecords.ObservableCollectionOfRecords;

        Debug.WriteLine("Values and types of each cell:");
        foreach (var record in collection)
        foreach (var cell in record.Cells)
            Debug.WriteLine($"Cell value: {cell.Value}, Cell data type: {cell.CellDataType}");
    }

    private void DEBUG_PrintColumnTypes(object sender, RoutedEventArgs e)
    {
        var workingFile = OpenedFilesManager.CurrentlyOpenedCollectionFile();

        if (workingFile == null)
            return;

        Debug.WriteLine("Columns and their data types:");
        foreach (var column in workingFile.CollectionOfRecords.DataGridManager.ColumnsAndDataTypes)
            Debug.WriteLine(column);
    }

    private void filmsGrid_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (e.Cancel)
            return;
        if (_isCheckingForExit)
        {
            e.Cancel = true;
            return;
        }

        _isCheckingForExit = true;
        // A close prompt can temporarily select a CSV-only file and disable File Preferences.
        var sidebarBeforeClose = (SidebarTab)SidebarTabs.SelectedValue;
        CollectionFile? selectedBeforeClose = GetCurrentlyOpenedTabWorkingTextFile();
        CollectionFile[] files = OpenedFilesManager.OpenedFiles.ToArray();
        try
        {
            foreach (CollectionFile collectionFile in files)
            {
                if (!collectionFile.DataGrid.CommitEdit(DataGridEditingUnit.Cell, true) ||
                    !collectionFile.DataGrid.CommitEdit(DataGridEditingUnit.Row, true))
                {
                    OpenedFilesManager.SelectFile(collectionFile);
                    e.Cancel = true;
                    return;
                }

                if (!collectionFile.HasUnsavedChanges)
                    continue;

                OpenedFilesManager.SelectFile(collectionFile);
                if (!collectionFile.TryPrepareForClose(false, this))
                {
                    e.Cancel = true;
                    return;
                }
            }

            // Capture paths after Save As supplies names for saved drafts. Keep tabs
            // and declined edits intact until every close confirmation succeeds.
            SettingsManager.SessionFilePaths = files.Select(file => file.Filepath).ToArray();
            SettingsManager.ActiveSessionFilePath = !string.IsNullOrWhiteSpace(selectedBeforeClose?.Filepath)
                ? selectedBeforeClose.Filepath
                : SettingsManager.SessionFilePaths.LastOrDefault() ?? string.Empty;
            SettingsManager.LastPath = SettingsManager.ActiveSessionFilePath;
            SettingsManager.WindowLeft = Left;
            SettingsManager.WindowTop = Top;
            SettingsManager.WindowWidth = Width;
            SettingsManager.WindowHeight = Height;
            SettingsManager.SelectedSidebarTab = sidebarBeforeClose;
            SettingsManager.CollectionStatisticsExpanded = CollectionStatisticsExpander.IsExpanded;
            SettingsManager.SaveToConfFile();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or InvalidOperationException)
        {
            e.Cancel = true;
            MessageBox.Show(this, $"Could not finish closing the application: {exception.Message}",
                "Close application", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _isCheckingForExit = false;
        }
    }

    private void NewFileActionPrepareContextMenu()
    {
        ContextMenu contextMenu = new ContextMenu();

        foreach (CommonCollectionType commonCollection in CommonCollections.GetAllCollectionsAlphabetically())
        {
            MenuItem menuItem = new MenuItem
            {
                Header = commonCollection.DisplayName,
                Icon = commonCollection.GetIconImage()
            };

            menuItem.Click += (sender, e) =>
            {
                bool useJson = SettingsManager.JsonForNewFiles == NewFileJsonPreference.Yes;
                if (SettingsManager.JsonForNewFiles == NewFileJsonPreference.AskEachTime)
                {
                    var dialog = new JsonCompanionDialog(true) { Owner = this };
                    dialog.ShowDialog();
                    if (dialog.Result == JsonCompanionDialog.Choice.Cancel)
                        return;
                    useJson = dialog.Result == JsonCompanionDialog.Choice.Primary;
                }

                OpenedFilesManager.CreateEmptyCollectionFile(commonCollection);
                CollectionFile newCollection = OpenedFilesManager.OpenedFiles.Last();
                newCollection.SetCompanionStorage(useJson);
                if (useJson && !newCollection.HasUnsavedChanges)
                    newCollection.NotifyMetadataChanged();
            };
            contextMenu.Items.Add(menuItem);
        }

        ButtonNewFile.ContextMenu = contextMenu;
    }

    private void OpenContainingFolder(object sender, RoutedEventArgs e)
    {
        if (File.Exists(OpenedFilesManager.CurrentlyOpenedCollectionFile().Filepath))
            Process.Start("explorer.exe", "/select, " + OpenedFilesManager.CurrentlyOpenedCollectionFile().Filepath);
        else
            Debug.WriteLine($"{OpenedFilesManager.CurrentlyOpenedCollectionFile().Filepath} cannot be found");
    }

    private void OpenFileButton_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog openFileDialog = new OpenFileDialog();
        openFileDialog.Title = "Open file";
        openFileDialog.Filter = "Text files (*.txt), (*.csv)|*.txt;*.csv";

        openFileDialog.InitialDirectory = Directory.GetCurrentDirectory();
        // todo instead of current directory, open the same path of most recent opened file

        if (openFileDialog.ShowDialog() == true) OpenedFilesManager.CreateNewCollectionFile(openFileDialog.FileName);
    }

    private void RestorePreviousSession()
    {
        if (!SettingsManager.RestorePreviousSession)
            return;

        string[] paths = SettingsManager.SessionFilePaths.ToArray();
        string activePath = SettingsManager.ActiveSessionFilePath;
        List<string> errors = new();
        foreach (string path in paths)
        {
            if (!File.Exists(path))
                continue;

            try
            {
                OpenedFilesManager.CreateNewCollectionFile(path);
            }
            catch (Exception exception) when
                (exception is IOException or UnauthorizedAccessException or FormatException)
            {
                errors.Add($"{path}\n{exception.Message}");
            }
        }

        if (OpenedFilesManager.FindOpenFile(activePath) is CollectionFile activeFile)
            OpenedFilesManager.SelectFile(activeFile);

        if (errors.Count > 0)
            MessageBox.Show(this,
                "Some files from the previous session could not be reopened:\n\n" + string.Join("\n\n", errors),
                "Restore previous session", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenLocalFolderButton_Click(object sender, RoutedEventArgs e)
    {
        LocalFilmsFilesService.OpenMyDataDirectoryFileExplorer();
    }

    /// <summary>
    ///     Checks if DataContext of RadioButton is of CellDataType.
    ///     Finds ColumnInformation associated with RadioButton.
    ///     Sets the columnInfo.SelectedCellDataType to columnInfo.SelectedCellDataType
    ///     which is RadioButton DataContext value.
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void RadioButton_Checked(object sender, RoutedEventArgs e)
    {
        var clickedRadioButton = sender as RadioButton;
        if (clickedRadioButton == null) return;

        // Get the selected type from the RadioButton content
        if (clickedRadioButton.DataContext is CellDataType selectedType)
        {
            // Navigate up the visual tree to find the parent ColumnInformation
            var columnInfo = FindAncestor<StackPanel>(clickedRadioButton)?.DataContext as ColumnInformation;
            if (columnInfo != null) columnInfo.SelectedCellDataType = selectedType;
        }
    }

    private void RemoveColumnButton_Click(object sender, RoutedEventArgs e)
    {
        OpenedFilesManager.CurrentlyOpenedCollectionFile()?.CollectionOfRecords.IdentifyColumnForDeletion();
    }

    private void RenameColumnButton_Click(object sender, RoutedEventArgs e)
    {
        OpenedFilesManager.CurrentlyOpenedCollectionFile()?.CollectionOfRecords.RenameColumn();
    }

    private void ResetColumnsWidthAndOrder(object sender, RoutedEventArgs e)
    {
        GetCurrentlyOpenedTabWorkingTextFile()?.CollectionOfRecords.DataGridManager.ResetToDefault();
    }

    private void RevertChangesButton_Click(object sender, RoutedEventArgs e)
    {
        CollectionFile? workingTextFile = GetCurrentlyOpenedTabWorkingTextFile();
        if (workingTextFile?.RevertChanges() == true)
            UpdateCurrentCollectionUi();
    }

    private void SaveAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (CollectionFile collectionFile in OpenedFilesManager.OpenedFiles)
            if (collectionFile.HasUnsavedChanges)
                collectionFile.Save();
    }

    private void SaveAs(object sender, RoutedEventArgs e)
    {
        GetCurrentlyOpenedTabWorkingTextFile()?.SaveAs();
    }

    private void SaveButtonAction(object sender, RoutedEventArgs e)
    {
        GetCurrentlyOpenedTabWorkingTextFile()?.Save();
    }

    private void SaveLocally(object sender, RoutedEventArgs e)
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is not CollectionFile collectionFile)
            return;

        try
        {
            new LocalFilmsFilesService(collectionFile).SaveFileInProgramDirectory();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, exception.Message, "Save locally", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void searchClearButton_ClearText(object sender, RoutedEventArgs e)
    {
        searchTextBox.Clear();
        searchTextBox.Focus();
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (clearSearchButton == null) return;
        clearSearchButton.Visibility = searchTextBox.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        ApplySearchFilter();
    }

    private void ApplySearchFilter()
    {
        if (GetCurrentlyOpenedTabWorkingTextFile() is CollectionFile collection)
            SearchManager.ApplyFilter(collection.DataGrid, searchTextBox.Text);
    }

    private void SelectLastButton(object sender, RoutedEventArgs e)

    {
        GetCurrentlyOpenedTabWorkingTextFile()?.ScrollToBottomOfList();
    }


    private void OpenedCollectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshOpenedCollections();
    }

    private void RefreshOpenedCollections()
    {
        foreach (CollectionFile collection in _observedCollections.Except(OpenedFilesManager.OpenedFiles).ToArray())
        {
            UnsubscribeFromCollection(collection);
            _observedCollections.Remove(collection);
        }

        foreach (CollectionFile collection in OpenedFilesManager.OpenedFiles)
        {
            if (!_observedCollections.Add(collection))
                continue;

            collection.ContentChanged += CollectionFileContentChanged;
            collection.UnsavedChangesChanged += CollectionFileUnsavedChangesChanged;
            collection.CommonCollectionTypeChanged += CollectionFileMetadataChanged;
            collection.MetadataChanged += CollectionFileMetadataChanged;
            collection.MetadataReplaced += CollectionFileReloadedOrSaved;
            collection.FileSaved += CollectionFileReloadedOrSaved;
            collection.DataGrid.SelectedCellsChanged += CollectionGridSelectedCellsChanged;
        }

        _viewModel.CollectionActions = _viewModel.CollectionActions with
        {
            CanSaveAll = HasUnsavedCollections()
        };
    }

    private void UnsubscribeFromCollection(CollectionFile collection)
    {
        collection.ContentChanged -= CollectionFileContentChanged;
        collection.UnsavedChangesChanged -= CollectionFileUnsavedChangesChanged;
        collection.CommonCollectionTypeChanged -= CollectionFileMetadataChanged;
        collection.MetadataChanged -= CollectionFileMetadataChanged;
        collection.MetadataReplaced -= CollectionFileReloadedOrSaved;
        collection.FileSaved -= CollectionFileReloadedOrSaved;
        collection.DataGrid.SelectedCellsChanged -= CollectionGridSelectedCellsChanged;
    }

    private void UpdateCollectionActions(CollectionFile? collection)
    {
        _viewModel.CollectionActions = _viewModel.CollectionActions with
        {
            HasOpenCollection = collection != null,
            HasRecords = collection?.HasAtLeastOneRecord() == true,
            HasSelectedCells = collection?.HasSelectedCells() == true,
            CanEditSelectedColumn = collection?.GetDataGridManager().SelectedEditableColumnIndex >= 0,
            HasUnsavedChanges = collection?.HasUnsavedChanges == true,
            CanOpenContainingFolder = collection?.DoesExistOnDisk() == true,
            CanSaveLocally = collection != null && !collection.DoesExistInLocalMyDataFolder()
        };
    }

    private static bool HasUnsavedCollections()
    {
        return OpenedFilesManager.OpenedFiles.Any(collection => collection.HasUnsavedChanges);
    }

    private void CollectionGridSelectedCellsChanged(object? sender, SelectedCellsChangedEventArgs e)
    {
        CollectionFile? collection = GetCurrentlyOpenedTabWorkingTextFile();
        if (collection != null && ReferenceEquals(sender, collection.DataGrid))
            _viewModel.CollectionActions = _viewModel.CollectionActions with
            {
                HasSelectedCells = collection.HasSelectedCells(),
                CanEditSelectedColumn = collection.GetDataGridManager().SelectedEditableColumnIndex >= 0
            };
    }

    private void UpdateFileInformation()
    {
        CollectionFile? collectionFile = GetCurrentlyOpenedTabWorkingTextFile();
        _isUpdatingFileInformation = true;
        try
        {
            TextBoxFilePath.Text = collectionFile?.Filepath ?? string.Empty;
            DelimiterComboBox.SelectedValue = collectionFile?.Delimiter;

            bool hasPreferences = collectionFile?.Metadata.StoreInJson == true;
            if (!hasPreferences && FilePreferencesTab.IsSelected)
                FileInformationTab.IsSelected = true;
            FilePreferencesTab.IsEnabled = hasPreferences;
            FilePreferencesTab.ToolTip = hasPreferences ? null : "Tick “Use JSON companion file” in File information.";
            UpdateDatePreferences(hasPreferences ? collectionFile : null);

            CommonCollectionType? type = hasPreferences ? collectionFile!.CommonCollectionType : null;
            var types = CommonCollections.GetAllCollectionsAlphabetically();
            // Keep a custom type from this file selectable without adding it to other collections.
            CollectionTypeComboBox.ItemsSource = type != null && !types.Contains(type) ? types.Append(type) : types;
            CollectionTypeComboBox.SelectedItem = type;
        }
        finally
        {
            _isUpdatingFileInformation = false;
        }
    }

    private void UpdateDatePreferences(CollectionFile? file)
    {
        var target = file?.CollectionOfRecords.DefaultDateColumn;
        defaultDateBox.IsChecked = file?.Metadata.DateSettings.DefaultDateIsToday == true;
        defaultDateBox.IsEnabled = target != null;
        defaultDateBox.ToolTip = target == null ? "Choose an autofill column first." : null;
        DateFormatComboBox.SelectedValue = file?.Metadata.DateSettings.Format;

        var columns = file?.GetDataGridManager().ColumnsAndDataTypes.Where(column => !column.IsGenerated).ToList() ??
                      [];
        var headers = columns.ToLookup(column => column.Header);
        var choices = new List<DateColumnChoice> { new(null, "None") };
        for (int i = 0; i < columns.Count; i++)
        {
            var column = columns[i];
            string label = string.IsNullOrWhiteSpace(column.Header) ? $"Unnamed column {i + 1}"
                : headers[column.Header].Count() > 1 ? $"{column.Header} (column {i + 1})" : column.Header;
            choices.Add(new DateColumnChoice(column, label));
        }

        if (DateColumnComboBox.ItemsSource is not List<DateColumnChoice> previous || !previous.SequenceEqual(choices))
            DateColumnComboBox.ItemsSource = choices;
        DateColumnComboBox.SelectedIndex = choices.FindIndex(choice => choice.Column == target);
    }

    private void CollectionFileMetadataChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, GetCurrentlyOpenedTabWorkingTextFile()))
            UpdateFileInformation();
    }

    private void CollectionFileReloadedOrSaved(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, GetCurrentlyOpenedTabWorkingTextFile()))
            UpdateCurrentCollectionUi();
    }

    private void CollectionFileContentChanged(object? sender, EventArgs e)
    {
        CollectionFile? collection = GetCurrentlyOpenedTabWorkingTextFile();
        if (collection != null && ReferenceEquals(sender, collection))
        {
            UpdateCollectionActions(collection);
            SearchManager.RefreshAfterChange(collection.DataGrid);
        }
    }

    private void CollectionFileUnsavedChangesChanged(object? sender, EventArgs e)
    {
        CollectionFile? collection = GetCurrentlyOpenedTabWorkingTextFile();
        _viewModel.CollectionActions = _viewModel.CollectionActions with
        {
            HasUnsavedChanges = collection?.HasUnsavedChanges == true,
            CanSaveAll = HasUnsavedCollections()
        };

        if (ReferenceEquals(sender, collection))
            UpdateStageTitle();
    }

    private async void ManualCheckForUpdate(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(CheckForUpdateService.CheckAsync);
    }

#if DEBUG
    private Task SimulateUpdateAsync(bool stable = false, bool beta = false)
    {
        return CheckForUpdatesAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            return CheckForUpdateService.Simulate(ProgramInformation.Version, stable, beta);
        });
    }
#endif

    private async Task CheckForUpdatesAsync(Func<Task<IReadOnlyList<AvailableUpdate>>> check, bool showPanel = true)
    {
        if (showPanel)
            OpenProgramUpdates();

        if (!CheckUpdatesButton.IsEnabled)
            return;

        ShowUpdateStatus("Checking for updates…", checking: true);
        try
        {
            var updates = await check();
            string message = updates switch
            {
                [] => "No updates found.",
                [{ Channel: UpdateChannel.Stable }] => "Stable update available",
                [var preview] => $"Only a {preview.Channel.ToString().ToLowerInvariant()} update is available.",
                _ => $"{updates.Count} updates available"
            };
            ShowUpdateStatus(message, updates);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not check for updates: {ex.Message}");
            ShowUpdateStatus("Couldn’t check for updates. Please try again.");
        }

        if (showPanel && SettingsTab.IsSelected)
            SettingsScrollViewer.ScrollToEnd();
    }

    private void ShowUpdateStatus(string message, IReadOnlyList<AvailableUpdate>? updates = null, bool checking = false)
    {
        CheckUpdatesButton.IsEnabled = !checking;
        UpdateResults.Visibility = Visibility.Visible;
        string prefix = updates is [{ Page: null }, ..] ? "Simulation · " : string.Empty;
        SettingsUpdateBlock.Text = prefix + message;
        UpdateProgress.Visibility = checking ? Visibility.Visible : Visibility.Collapsed;
        AvailableUpdates.ItemsSource = updates;

        var visibility = updates is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        TextBlockNewVersion.Visibility = ImageNewVersion.Visibility = visibility;
        PanelVersion.Background = updates is [{ Channel: UpdateChannel.Stable }, ..] ? Brushes.LemonChiffon : null;
        UpdateNotification.Text = prefix + updates switch
        {
            [var only] => $"{only.DisplayName} available",
            [var stable, var preview] => $"{stable.DisplayName} and {preview.DisplayName} available",
            _ => string.Empty
        };
    }

    private void ShowProgramUpdates(object sender, RoutedEventArgs e)
    {
        OpenProgramUpdates();
    }

    private void OpenProgramUpdates()
    {
        SettingsTab.IsSelected = true;
        SettingsScrollViewer.ScrollToEnd();
    }

    private void OpenUpdatePage(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Couldn’t open the release page in your browser.\n{e.Uri}",
                "Program updates", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.IsKeyDown(Key.D) && Keyboard.IsKeyDown(Key.LeftCtrl))
        {
            Width = 1200;
            Height = 600;
        }
    }

    private sealed record DateColumnChoice(ColumnInformation? Column, string Label);
}