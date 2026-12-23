using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WatchedFilmsTracker.Source.Helpers;

namespace WatchedFilmsTracker.Source.Views;

/// <summary>Builds the record editor view without performing collection or file operations.</summary>
internal static class CollectionGridFactory
{
    public static (Grid Container, DataGrid RecordsGrid) Create(Func<string> getSelectedText)
    {
        Grid container = new() { Name = "grid" };
        DataGrid recordsGrid = new()
        {
            Name = "dataGrid",
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserResizeRows = false,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            ColumnWidth = DataGridLength.Auto,
            AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(0xD6, 0xE2, 0xFF)),
            AlternationCount = 4,
            SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        recordsGrid.CellStyle = CreateCellStyle(recordsGrid, getSelectedText);
        if (!SystemParameters.HighContrast)
        {
            recordsGrid.Resources[SystemColors.InactiveSelectionHighlightBrushKey] =
                new SolidColorBrush(Color.FromRgb(0x49, 0x61, 0x7F));
            recordsGrid.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = Brushes.White;
        }

        ScrollViewer.SetCanContentScroll(recordsGrid, true);
        ScrollViewer.SetVerticalScrollBarVisibility(recordsGrid, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(recordsGrid, ScrollBarVisibility.Auto);
        container.Children.Add(recordsGrid);
        return (container, recordsGrid);
    }

    private static Style CreateCellStyle(DataGrid grid, Func<string> getSelectedText)
    {
        var search = new MenuItem { Header = "Search Google" };
        var menu = new ContextMenu { Items = { search } };
        menu.Opened += (_, _) =>
        {
            // DataGrid has already selected the clicked cell or kept the existing selection.
            string query = getSelectedText();
            search.Icon ??= ImageHelper.GetPixelImageFromAssets("ButtonIcons/searchInternetForFilm.png");
            search.CommandParameter = query.Length > 0
                ? $"https://www.google.com/search?q={Uri.EscapeDataString(query)}"
                : null;
            search.IsEnabled = search.CommandParameter != null;
        };
        search.Click += (_, _) =>
        {
            if (search.CommandParameter is not string url)
                return;

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                MessageBox.Show(Window.GetWindow(grid), "Couldn’t open Google in your browser.",
                    "Search Google", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };

        // Leave the text editor's cut, copy and paste menu intact.
        var style = new Style(typeof(DataGridCell));
        var display = new Trigger { Property = DataGridCell.IsEditingProperty, Value = false };
        display.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, menu));
        style.Triggers.Add(display);
        return style;
    }
}