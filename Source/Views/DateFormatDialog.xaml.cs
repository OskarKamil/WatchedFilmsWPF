using System.Windows;
using WatchedFilmsTracker.Source.ManagingRecords;
using WatchedFilmsTracker.Source.Models;

namespace WatchedFilmsTracker.Source.Views;

public partial class DateFormatDialog : Window
{
    internal DateFormatDialog(DateFormatChange change)
    {
        InitializeComponent();
        OldFormatText.Text = change.OldFormat;
        NewFormatText.Text = change.NewFormat;
        OldExampleText.Text = DateSettings.Example(change.OldFormat);
        NewExampleText.Text = DateSettings.Example(change.NewFormat);

        QuestionText.Text = change.Dates.Count switch
        {
            0 => "Change the date format?",
            1 => "Convert 1 existing date?",
            int count => $"Convert {count:N0} existing dates?"
        };
        if (change.Dates.Count == 0)
            ScopeText.Visibility = ConvertButton.Visibility = Visibility.Collapsed;

        if (change.Unmatched == 0)
            UnmatchedText.Visibility = Visibility.Collapsed;
        else
            UnmatchedText.Text = change.Unmatched == 1
                ? $"1 value does not match {change.OldFormat} and will stay unchanged."
                : $"{change.Unmatched:N0} values do not match {change.OldFormat} and will stay unchanged.";
    }

    public bool ConvertDates { get; private set; }

    private void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        ConvertDates = true;
        DialogResult = true;
    }

    private void FormatOnlyButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}