using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using WatchedFilmsTracker.Source.GUIimprovements;
using WatchedFilmsTracker.Source.Managers;
using WatchedFilmsTracker.Source.ManagingDataGrid;
using WatchedFilmsTracker.Source.Models;
using WatchedFilmsTracker.Source.Persistence;
using WatchedFilmsTracker.Source.Persistence.Json;
using WatchedFilmsTracker.Source.Views;
using static WatchedFilmsTracker.Source.Models.CommonCollections;

namespace WatchedFilmsTracker.Source.ManagingRecords;

/// <summary>
///     Owns an open collection's editing lifecycle and change notifications.
///     Persistence belongs to CollectionFileStore; SQL execution and refresh state
///     belong to the statistics service and session.
/// </summary>
public class CollectionFile
{
    private readonly CollectionFileStore fileStore = new();
    private readonly CommonCollectionType? initialCollectionType;

    public string Filepath = string.Empty;

    private CommonCollectionType? _commonCollectionType;

    private bool _hasUnsavedChanges;

    private CollectionOfRecords? _subscribedCollectionOfRecords;

    private bool isLoading;

    public CollectionFile(CommonCollectionType commonCollection)
    {
        initialCollectionType = commonCollection;
        CommonCollectionType = commonCollection;
        DataGrid = CreateGridInTheUi();
        CollectionOfRecords = new CollectionOfRecords(this);

        Metadata.StoreInJson = SettingsManager.JsonForNewFiles == NewFileJsonPreference.Yes;
        CollectionOfRecords.CreateDefaultColumnsForCommonCollectionType();
        DataGrid.ItemsSource = GetObservableCollectionOfRecords();
        AfterFileHasBeenLoaded();
    }

    public CollectionFile(string filepath)
    {
        CommonCollectionType = GetCommonCollectionByName(CollectionType.Other);
        DataGrid = CreateGridInTheUi();
        Filepath = OpenedFilesManager.NormalizePath(filepath);
        CollectionOfRecords = new CollectionOfRecords(this);

        ReadTextFile();

        DataGrid.ItemsSource = GetObservableCollectionOfRecords();
        AfterFileHasBeenLoaded();
    }

    public CollectionOfRecords CollectionOfRecords { get; set; }

    public CommonCollectionType? CommonCollectionType
    {
        get => _commonCollectionType;
        set
        {
            if (_commonCollectionType != value)
            {
                _commonCollectionType = value;
                Metadata.CollectionType = value!.Name;
                CommonCollectionTypeChanged?.Invoke(this,
                    new CommonCollectionTypeChangedEventArgs(_commonCollectionType!));
            }
        }
    }

    public DataGrid DataGrid { get; set; }

    public Action<object, RoutedEventArgs>? DeleteRecordAction { get; set; }

    public Grid? Grid { get; private set; }

    public Metadata Metadata { get; private set; } = new();

    public string CompanionFilePath => string.IsNullOrWhiteSpace(Filepath)
        ? string.Empty
        : MetadataStore.GetSidecarPath(Filepath);

    public bool CompanionFileExists => File.Exists(CompanionFilePath);

    /// <summary>The delimiter used on subsequent saves; changing it never reparses live records.</summary>
    public string Delimiter
    {
        get => DelimiterOptions.IsSupported(Metadata.Delimiter) ? Metadata.Delimiter! : "\t";
        set
        {
            if (!DelimiterOptions.IsSupported(value))
                throw new ArgumentException("Choose a supported delimiter.", nameof(value));
            if (Delimiter == value)
                return;

            Metadata.Delimiter = value;
            NotifyMetadataChanged();
        }
    }

    /// <summary>
    ///     Indicates whether the content has changed since the last load, save or revert.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        private set
        {
            if (_hasUnsavedChanges != value)
            {
                string filename = Path.GetFileName(Filepath);
                Debug.WriteLine("Unsaved changes set to: " + value + " for file: " + filename);
                _hasUnsavedChanges = value;
                UnsavedChangesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///     Raised for every content mutation, including subsequent mutations while the file is already dirty.
    /// </summary>
    public event EventHandler? ContentChanged;

    public event EventHandler? MetadataChanged;

    public event EventHandler? MetadataReplaced;

    public event EventHandler? FileSaved;

    public event EventHandler<CommonCollectionTypeChangedEventArgs>? CommonCollectionTypeChanged;

    public event EventHandler? FileClosing;

    /// <summary>
    ///     Raised only when <see cref="HasUnsavedChanges" /> changes between dirty and clean.
    /// </summary>
    public event EventHandler? UnsavedChangesChanged;

    private void AfterFileHasBeenLoaded()
    {
        SubscribeToCollectionChanges();
        HasUnsavedChanges = false;

        DataGrid.AlternatingRowBackground = new SolidColorBrush(SystemAccentColour.GetBrightAccentColourRGB());

        SettingsManager.LastPath = Filepath;

        if (SettingsManager.ScrollLastPosition)
            ScrollToBottomOfList();
    }

    private void MarkAsModified()
    {
        HasUnsavedChanges = true;
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    private DataGrid CreateGridInTheUi()
    {
        var view = CollectionGridFactory.Create(() => GetDataGridManager().GetSelectedText());
        Grid = view.Container;
        return view.RecordsGrid;
    }

    public bool IsInCollectionsFolder()
    {
        return !string.IsNullOrEmpty(Filepath) && StorageFolders.Same(
            Path.GetDirectoryName(Filepath), SettingsManager.CollectionsFolder);
    }

    internal void Relocate(string path)
    {
        // The folder moved on disk. Keep the live grid, pending edits and dirty flag intact.
        Filepath = path;
        Metadata.SidecarPath = CompanionFilePath;
        FileSaved?.Invoke(this, EventArgs.Empty);
    }

    public bool DoesExistOnDisk()
    {
        return File.Exists(Filepath);
    }

    public DataGridManager GetDataGridManager()
    {
        return CollectionOfRecords.DataGridManager;
    }

    public ObservableCollection<RecordModel> GetObservableCollectionOfRecords()
    {
        return CollectionOfRecords.ObservableCollectionOfRecords;
    }

    public IList<DataGridCellInfo> GetSelectedCells()
    {
        return DataGrid.SelectedCells;
    }

    public bool HasAtLeastOneRecord()
    {
        return GetObservableCollectionOfRecords().Count > 0;
    }

    public bool HasSelectedCells()
    {
        return DataGrid.SelectedCells.Count > 0;
    }

    public void OpenFilepath(string? newFilePath)
    {
        if (string.IsNullOrWhiteSpace(newFilePath))
            return;

        if (OpenedFilesManager.FindOpenFile(newFilePath, this) is { } existing)
        {
            OpenedFilesManager.SelectFile(existing);
            return;
        }

        if (!File.Exists(newFilePath))
            return;

        Filepath = OpenedFilesManager.NormalizePath(newFilePath);
        ReadTextFile();
        AfterFileHasBeenLoaded();
    }

    public void OpenFilepathButSaveChangesFirst(string? newFilePath)
    {
        if (HasUnsavedChanges && !Save())
            return;
        OpenFilepath(newFilePath);
    }

    private void ReadTextFile()
    {
        isLoading = true;
        try
        {
            (CollectionDataSnapshot Data, Metadata Metadata) document = fileStore.Load(Filepath);
            Metadata = document.Metadata;
            ApplyMetadataCollectionType();
            CollectionOfRecords.ReplaceContents(document.Data.Columns, document.Data.Rows);
        }
        finally
        {
            isLoading = false;
        }

        MetadataReplaced?.Invoke(this, EventArgs.Empty);
    }

    /// <returns>
    ///     Returns true is file has been saved. Returns false is file has not been saved.
    /// </returns>
    public bool Save()
    {
        return string.IsNullOrEmpty(Filepath) || !Path.Exists(Path.GetDirectoryName(Filepath))
            ? SaveAs()
            : TrySaveFileAtLocation(Filepath);
    }

    /// <returns>
    ///     Returns true if user pressed Save. Returns false if user pressed Cancel or closed the window.
    /// </returns>
    public bool SaveAs(string? collectionsFolder = null)
    {
        SaveFileDialog saveFileDialog = new SaveFileDialog
        {
            Title = collectionsFolder == null ? "Save file as" : "Save to collections folder",
            Filter = "Text files (*.txt), (*.csv)|*.txt;*.csv"
        };
        saveFileDialog.FileOk += (_, eventArgs) =>
        {
            if (collectionsFolder != null && !StorageFolders.Same(
                    Path.GetDirectoryName(saveFileDialog.FileName), collectionsFolder))
            {
                eventArgs.Cancel = true;
                MessageBox.Show(Application.Current?.MainWindow!,
                    $"Choose a file in '{collectionsFolder}'. Use Save As to save elsewhere.",
                    "Save to collections folder", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (collectionsFolder != null && !File.Exists(saveFileDialog.FileName) &&
                File.Exists(MetadataStore.GetSidecarPath(saveFileDialog.FileName)))
            {
                eventArgs.Cancel = true;
                MessageBox.Show(Application.Current?.MainWindow!,
                    "A JSON companion already uses this name. Choose a different file name.",
                    "Save to collections folder", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (OpenedFilesManager.FindOpenFile(saveFileDialog.FileName, this) != null)
            {
                eventArgs.Cancel = true;
                MessageBox.Show(Application.Current?.MainWindow!,
                    "This file is already open in another tab. Choose a different file name or switch to that tab.",
                    "File already open", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        };

        if (collectionsFolder != null)
        {
            saveFileDialog.InitialDirectory = collectionsFolder;
            saveFileDialog.DefaultExt = ".csv";
            saveFileDialog.FileName = string.IsNullOrEmpty(Filepath) ? "Collection.csv" : Path.GetFileName(Filepath);
        }
        else if (!string.IsNullOrEmpty(Filepath))
        {
            string parentDirectory = Directory.GetParent(Filepath)?.FullName!;
            if (!string.IsNullOrEmpty(parentDirectory)) saveFileDialog.InitialDirectory = parentDirectory;
        }

        return saveFileDialog.ShowDialog() == true && TrySaveFileAtLocation(saveFileDialog.FileName);
    }

    private bool TrySaveFileAtLocation(string path)
    {
        try
        {
            SaveFileAtLocation(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Application.Current?.MainWindow!, $"Could not save '{path}'.\n\n{exception.Message}",
                "Save collection", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public bool RevertChanges()
    {
        if (!HasUnsavedChanges)
            return true;

        if (string.IsNullOrEmpty(Filepath))
        {
            isLoading = true;
            try
            {
                CommonCollectionType = initialCollectionType ?? CommonCollectionType;
                Metadata = new Metadata
                {
                    CollectionType = CommonCollectionType!.Name,
                    StoreInJson = Metadata.StoreInJson
                };
                CollectionOfRecords.CreateDefaultColumnsForCommonCollectionType();
            }
            finally
            {
                isLoading = false;
            }

            MetadataReplaced?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            if (!File.Exists(Filepath))
                return false;

            ReadTextFile();
        }

        HasUnsavedChanges = false;
        return true;
    }

    public void SaveFileAtLocation(string filepath)
    {
        WriteTextFile(filepath);
        HasUnsavedChanges = false;
        FileSaved?.Invoke(this, EventArgs.Empty);
    }

    public void NotifyMetadataChanged()
    {
        HasUnsavedChanges = true;
        MetadataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Applies companion storage without saving or reloading live records. For a collection
    ///     that has not been saved, remembers the choice until its first save supplies a path.
    ///     The caller is responsible for confirming deletion before setting deleteExisting.
    /// </summary>
    public void SetCompanionStorage(bool enabled, bool deleteExisting = false)
    {
        bool hasSavedCollection = DoesExistOnDisk();
        bool originalStorage = Metadata.StoreInJson;
        string originalPath = Metadata.SidecarPath;
        string originalError = Metadata.LoadError;
        try
        {
            if (enabled)
            {
                Metadata.StoreInJson = true;
                if (hasSavedCollection)
                {
                    MetadataStore.Save(Filepath, Metadata);
                }
                else
                {
                    Metadata.SidecarPath = CompanionFilePath;
                    Metadata.LoadError = string.Empty;
                }
            }
            else
            {
                if (deleteExisting && CompanionFileExists)
                    File.Delete(CompanionFilePath);

                Metadata.StoreInJson = false;
                Metadata.SidecarPath = CompanionFilePath;
                Metadata.LoadError = string.Empty;
            }
        }
        catch
        {
            Metadata.StoreInJson = originalStorage;
            Metadata.SidecarPath = originalPath;
            Metadata.LoadError = originalError;
            throw;
        }

        if (!hasSavedCollection && originalStorage != enabled)
            NotifyMetadataChanged();
        else
            // Saved collections are already persisted. Preserve any existing dirty record state.
            MetadataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Captures the live records, including unsaved edits, for persistence or SQL queries.</summary>
    public CollectionDataSnapshot CreateStatisticsSnapshot()
    {
        return CollectionOfRecords.CreateSnapshot();
    }

    public void ScrollToBottomOfList()
    {
        if (GetObservableCollectionOfRecords().Count > 0)
            DataGrid.ScrollIntoView(GetObservableCollectionOfRecords()
                .ElementAt(GetObservableCollectionOfRecords().Count - 1));
    }

    private SaveChangesDialog.CustomDialogResult ShowSaveChangesDialog(Window? owner = null)
    {
        SaveChangesDialog dialog = new SaveChangesDialog(Filepath)
        {
            Owner = owner ?? Application.Current?.MainWindow
        };
        dialog.ShowDialog();

        return dialog.Result;
    }

    /// <summary>Resolves unsaved changes without closing the tab or discarding live edits.</summary>
    public bool TryPrepareForClose(bool useAutoSave = true, Window? owner = null)
    {
        if (!HasUnsavedChanges)
            return true;

        if (useAutoSave && SettingsManager.AutoSave && !string.IsNullOrWhiteSpace(Filepath))
            return Save();

        return ShowSaveChangesDialog(owner) switch
        {
            SaveChangesDialog.CustomDialogResult.Save => Save(),
            SaveChangesDialog.CustomDialogResult.NotSave => true,
            _ => false
        };
    }

    /// <summary>Closes one tab after resolving its unsaved changes.</summary>
    public bool TryToCloseFile()
    {
        if (!TryPrepareForClose())
            return false;

        RaiseOnClosingFile();
        return true;
    }

    public void WriteTextFile(string newFilepath)
    {
        string fullPath = OpenedFilesManager.NormalizePath(newFilepath);
        if (OpenedFilesManager.FindOpenFile(fullPath, this) != null)
            throw new InvalidOperationException(
                "This file is already open in another tab. Choose a different file name.");

        fileStore.Save(fullPath, CollectionOfRecords.CreateSnapshot(), Metadata);
        Filepath = fullPath;
    }

    private void ApplyMetadataCollectionType()
    {
        // Unknown type names are valid collection identities, with generic columns and icon.
        CommonCollectionType = Resolve(Metadata.CollectionType);
    }

    private void CollectionOfRecords_Changed(object? sender, EventArgs e)
    {
        if (!isLoading)
            MarkAsModified();
    }

    private void SubscribeToCollectionChanges()
    {
        if (_subscribedCollectionOfRecords != null)
            _subscribedCollectionOfRecords.Changed -= CollectionOfRecords_Changed;

        _subscribedCollectionOfRecords = CollectionOfRecords;
        _subscribedCollectionOfRecords.Changed += CollectionOfRecords_Changed;
    }

    private void RaiseOnClosingFile()
    {
        Debug.WriteLine("closing file event raised");
        FileClosing?.Invoke(this, EventArgs.Empty);
    }

    public class CommonCollectionTypeChangedEventArgs(CommonCollectionType newCommonCollectionType) : EventArgs
    {
        public CommonCollectionType NewCommonCollectionType { get; } = newCommonCollectionType;
    }
}