using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WatchedFilmsTracker.Source.Helpers;
using WatchedFilmsTracker.Source.ManagingRecords;
using WatchedFilmsTracker.Source.Models;

namespace WatchedFilmsTracker.Source.Managers;

internal static class OpenedFilesManager
{
    public static ObservableCollection<CollectionFile> OpenedFiles { get; set; } = new();
    public static TabControl? TabControl { get; set; }

    public static ObservableCollection<TabItem> TabsOfOpenedFiles { get; set; } = new();
    public static event EventHandler<NewFileLoadedEventArgs>? NewFileLoaded;

    public static string NormalizePath(string filePath)
    {
        return Path.GetFullPath(filePath);
    }

    /// <summary>Finds a saved-path collection without treating separate untitled tabs as duplicates.</summary>
    public static CollectionFile? FindOpenFile(string? filePath, CollectionFile? excluding = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        string fullPath = NormalizePath(filePath);
        return OpenedFiles.FirstOrDefault(file => !ReferenceEquals(file, excluding) &&
                                                  !string.IsNullOrWhiteSpace(file.Filepath) &&
                                                  string.Equals(NormalizePath(file.Filepath), fullPath,
                                                      StringComparison.OrdinalIgnoreCase));
    }

    public static void SelectFile(CollectionFile file)
    {
        int index = OpenedFiles.IndexOf(file);
        if (index < 0 || index >= TabsOfOpenedFiles.Count)
            return;

        TabItem tab = TabsOfOpenedFiles[index];
        tab.IsSelected = true;
        if (TabControl != null)
            TabControl.SelectedItem = tab;
    }

    private static void CloseTab(CollectionFile? collectionFile)
    {
        if (collectionFile != null)
        {
            int index = OpenedFiles.IndexOf(collectionFile);
            if (index >= 0)
            {
                if (TabsOfOpenedFiles.Count == 1)
                {
                    CreateEmptyCollectionFile(
                        CommonCollections.GetCommonCollectionByName(CommonCollections.CollectionType.Films));
                    TabsOfOpenedFiles[1].IsSelected = true;
                }
                else if (TabsOfOpenedFiles.Count - 1 > index)
                {
                    TabsOfOpenedFiles[index + 1].IsSelected = true;
                }
                else if (TabsOfOpenedFiles.Count - 1 == index)
                {
                    TabsOfOpenedFiles[index - 1].IsSelected = true;
                }

                OpenedFiles.RemoveAt(index);
                TabsOfOpenedFiles.RemoveAt(index);
            }
        }
    }

    public static void CreateEmptyCollectionFile(CommonCollectionType commonCollection)
    {
        AddCollectionFile(new CollectionFile(commonCollection));
    }

    public static void CreateNewCollectionFile(string filePath)
    {
        string fullPath = NormalizePath(filePath);
        if (FindOpenFile(fullPath) is { } existing)
        {
            SelectFile(existing);
            return;
        }

        AddCollectionFile(new CollectionFile(fullPath));
    }

    private static void AddCollectionFile(CollectionFile collectionFile)
    {
        OpenedFiles.Add(collectionFile);

        var newTab = CreateNewTab(collectionFile);

        TabsOfOpenedFiles.Add(newTab);

        newTab.Content = collectionFile.Grid;
        SelectFile(collectionFile);

        NewFileLoaded?.Invoke(null, new NewFileLoadedEventArgs(collectionFile));
        collectionFile.CommonCollectionTypeChanged += UpdateTabIconAndText;
        collectionFile.UnsavedChangesChanged += UpdateTabText;
        collectionFile.FileSaved += UpdateTabText;

        collectionFile.FileClosing += (sender, _) => { CloseTab((CollectionFile)sender!); };
    }

    public static TabItem CurrentlyOpenedTabItem()
    {
        return (TabItem)TabControl!.SelectedItem;
    }

    public static CollectionFile? CurrentlyOpenedCollectionFile()
    {
        if (TabControl?.SelectedItem is not TabItem selectedTab)
            return null;
        int indexOfTab = TabsOfOpenedFiles.IndexOf(selectedTab);
        if (indexOfTab < 0 || indexOfTab >= OpenedFiles.Count)
            return null;
        // Debug.WriteLine($"index of tab is {indexOfTab}, and number of tabs is: {TabsOfOpenedFiles.Count}, or {TabControl.Items.Count} or {OpenedFiles.Count}");
        return OpenedFiles[indexOfTab];
    }

    private static TabItem CreateNewTab(CollectionFile collectionFile)
    {
        TabItem tabItem = new TabItem();
        StackPanel stackPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        Image headerImage = collectionFile.CommonCollectionType.GetIconImage();

        string tabText = string.IsNullOrEmpty(collectionFile.Filepath)
            ? "new collection"
            : Path.GetFileName(collectionFile.Filepath);

        TextBlock textBlock = new TextBlock
        {
            Text = tabText,
            Margin = new Thickness(5, 0, 5, 0)
        };

        Image closeTabButtonImage = ImageHelper.GetPixelImageFromAssets("TabIcons/closeX.png");
        Button closeTabButton = new Button();

        closeTabButton.Click += (_, _) =>
        {
            Debug.WriteLine("button close tab clicked");
            collectionFile.TryToCloseFile();
        };
        tabItem.MouseDown += (_, e) =>
        {
            if (e.MiddleButton == MouseButtonState.Pressed)
                collectionFile.TryToCloseFile();
        };

        closeTabButton.Content = closeTabButtonImage;

        stackPanel.Children.Add(headerImage);
        stackPanel.Children.Add(textBlock);
        stackPanel.Children.Add(closeTabButton);

        tabItem.Header = stackPanel;
        tabItem.ToolTip = string.IsNullOrWhiteSpace(collectionFile.Filepath)
            ? "New collection (not saved)"
            : collectionFile.Filepath;

        return tabItem;
    }

    private static Image? GetImageFromTab(TabItem tabItem)
    {
        if (tabItem.Header is StackPanel headerPanel)
            if (headerPanel.Children[0] is Image headerImage)
                return headerImage;

        return null;
    }

    private static TextBlock? GetTextBlockFromTab(TabItem tabItem)
    {
        if (tabItem.Header is StackPanel headerPanel)
            if (headerPanel.Children[1] is TextBlock headerText)
                return headerText;

        return null;
    }

    private static void UpdateTabIconAndText(object? sender, CollectionFile.CommonCollectionTypeChangedEventArgs e)
    {
        if (sender is not CollectionFile file)
            return;
        int index = OpenedFiles.IndexOf(file);
        if (index >= 0 && GetImageFromTab(TabsOfOpenedFiles[index]) is { } image)
            image.Source = e.NewCommonCollectionType.GetIconImageSource();
    }

    private static void UpdateTabText(object? sender, EventArgs e)
    {
        if (sender is not CollectionFile collectionFile)
            return;
        int tabIndex = OpenedFiles.IndexOf(collectionFile);
        if (tabIndex >= 0 && tabIndex < TabsOfOpenedFiles.Count)
        {
            TabItem tabItem = TabsOfOpenedFiles[tabIndex];
            TextBlock? textBlock = GetTextBlockFromTab(tabItem);

            if (textBlock != null)
            {
                string name = string.IsNullOrWhiteSpace(collectionFile.Filepath)
                    ? "new collection"
                    : Path.GetFileName(collectionFile.Filepath);
                textBlock.Text = (collectionFile.HasUnsavedChanges ? "* " : string.Empty) + name;
            }

            tabItem.ToolTip = string.IsNullOrWhiteSpace(collectionFile.Filepath)
                ? "New collection (not saved)"
                : collectionFile.Filepath;
        }
    }

    public class NewFileLoadedEventArgs(CollectionFile collectionFile) : EventArgs
    {
        public CollectionFile NewCollectionFile { get; } = collectionFile;
    }
}