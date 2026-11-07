using System.Windows.Controls;

namespace WatchedFilmsTracker.Source.Buttons;

public static class ButtonManager
{
    public static List<Button> AlwaysActiveButtons { get; } = new();
    public static List<Button> AtLeastOneRecordButtons { get; } = new();
    public static List<Button> FileExistsOnDiskButtons { get; } = new();
    public static List<Button> FileIsNotInLocalMyDataDirectoryButtons { get; } = new();
    public static List<Button> OpenedFileButtons { get; } = new();
    public static List<Button> SelectedCellsButtons { get; } = new();
    public static List<Button> UnsavedChangeButtons { get; } = new();

    public static void DisableButtons(List<Button> buttons)
    {
        foreach (Button button in buttons)
        {
            button.IsEnabled = false;
            if (button.Content is StackPanel stackPanel)
                foreach (var child in stackPanel.Children)
                    if (child is Image image)
                        image.Opacity = 0.50;
        }
    }

    public static void EnableButtons(List<Button> buttons)
    {
        foreach (Button button in buttons)
        {
            button.IsEnabled = true;
            if (button.Content is StackPanel stackPanel)
                foreach (var child in stackPanel.Children)
                    if (child is Image image)
                        image.Opacity = 1.0;
        }
    }

    public static void SetButtonsState(List<Button> buttons, bool result)
    {
        if (result)
            EnableButtons(buttons);
        else if (!result)
            DisableButtons(buttons);
    }
}