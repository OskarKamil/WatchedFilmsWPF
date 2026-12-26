param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
[WatchedFilmsTracker.Source.Managers.SettingsManager]::LoadDefaultSettings()
[WatchedFilmsTracker.Source.Managers.SettingsManager]::FileSnapshotsEnabled = $false
[WatchedFilmsTracker.Source.Managers.SettingsManager]::JsonForNewFiles = 'Yes'

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

function New-Collection([string]$Name) {
    return [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new(
        [WatchedFilmsTracker.Source.Models.CommonCollections]::Resolve($Name))
}

$root = [IO.Directory]::CreateTempSubdirectory('WatchedFilmsTrackerDates-').FullName
$path = Join-Path $root 'records.csv'
$json = [IO.Path]::ChangeExtension($path, '.metadata.json')
$invariant = [Globalization.CultureInfo]::InvariantCulture
try {
    foreach ($name in 'Films', 'Games', 'Books', 'Comics', 'Series') {
        $file = New-Collection $name
        $records = $file.CollectionOfRecords
        $target = $records.DefaultDateColumn
        $index = $file.GetDataGridManager().ColumnsAndDataTypes.IndexOf($target)
        Assert-True ($index -gt 0 -and $target.Header -eq 'Finish Date' -and $target.CellDataType -eq 'Date' -and
            -not $file.HasUnsavedChanges) "$name has a typed finish date and starts clean."
        $records.AddEmptyRecordToList()
        $cells = $file.GetObservableCollectionOfRecords()[0].Cells
        Assert-True ($cells[$index].Value -ceq [DateTime]::Today.ToString('dd/MM/yyyy', $invariant) -and
            $cells[$index].ComparableValue -eq [DateTime]::Today -and
            @($cells | Where-Object Value).Count -eq 2) "$name inserts only the generated ID and today's date."
    }

    $file = New-Collection 'Other'
    $records = $file.CollectionOfRecords
    $manager = $file.GetDataGridManager()
    $columns = $manager.ColumnsAndDataTypes
    $records.SetDefaultDateColumn($columns[0])
    Assert-True ($null -eq $records.DefaultDateColumn -and -not $file.HasUnsavedChanges) 'A generic collection has no target and cannot autofill row numbers.'
    $manager.RenameColumnAt(2, 'Completed')
    $manager.RenameColumnAt(3, 'Completed')
    $records.AddRecordFromText("Before`t03.04.2025`t31.12.2024", "`t")
    $records.AddRecordFromText("After`t02.04.2025`t01.01.2025", "`t")
    $records.AddRecordFromText("Blank`t`t", "`t")
    $records.AddRecordFromText("Invalid`tunknown`t31.02.2025", "`t")
    $records.SetDefaultDateColumn($columns[3])
    $file.Metadata.DateSettings.DefaultDateIsToday = $true
    $file.Metadata.DateSettings.Format = 'dd.MM.yyyy'
    $manager.ChangeColumnDataType($columns[2], 'Date')
    $file.DataGrid.Columns[3].DisplayIndex = 1
    [void]$records.CreateNewColumnAtIndex(1, 'Score', 'Number', $false)
    $records.AddEmptyRecordToList()
    $row = $file.GetObservableCollectionOfRecords()[4]
    Assert-True ($row.Cells[4].Value -eq [DateTime]::Today.ToString('dd.MM.yyyy', $invariant) -and
        $row.Cells[3].Value -eq '' -and $row.Cells[1].CellDataType -eq 'Number') 'Display order, duplicate names and an insertion keep autofill on the selected field.'
    $file.SaveFileAtLocation($path)
    $saved = [IO.File]::ReadAllText($json) | ConvertFrom-Json
    Assert-True ($saved.columnSettings.Count -eq 4 -and $saved.columnSettings[3].isDefaultDateColumn -and
        $saved.columnSettings[3].dataType -eq 'Date' -and $saved.dateSettings.format -ceq 'dd.MM.yyyy' -and
        $saved.dateSettings.defaultDateIsToday) 'JSON stores the types, target and format in CSV order without the generated column.'

    $file = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($path)
    $records = $file.CollectionOfRecords
    $manager = $file.GetDataGridManager()
    $columns = $manager.ColumnsAndDataTypes
    $rows = $file.GetObservableCollectionOfRecords()
    Assert-True ($records.DefaultDateColumn -eq $columns[4] -and $columns[1].CellDataType -eq 'Number' -and
        $rows[0].Cells[3].ComparableValue -eq [DateTime]::new(2025,4,3) -and $rows[2].Cells[4].Value -eq '' -and
        -not $file.HasUnsavedChanges) 'Reopening restores the precise target and types before loading stored rows without filling blanks.'
    $grid = $file.DataGrid
    $grid.Items.SortDescriptions.Add([ComponentModel.SortDescription]::new($grid.Columns[4].SortMemberPath, 'Ascending'))
    $valid = @($grid.Items | Where-Object { $null -ne $_.Cells[4].ComparableValue })
    Assert-True ($valid.Count -eq 3 -and $valid[0].Cells[2].Value -eq 'Before' -and
        $valid[1].Cells[2].Value -eq 'After' -and $rows[3].Cells[4].Value -eq '31.02.2025') 'Dates sort across year boundaries alongside blank and invalid text.'
    $preview = $records.GetType().GetMethod('PreviewDateFormatChange', [Reflection.BindingFlags]'Instance,NonPublic')
    $apply = $records.GetType().GetMethod('ApplyDateFormatChange', [Reflection.BindingFlags]'Instance,NonPublic')
    $change = $preview.Invoke($records, @('yyyy-MM-dd'))
    Assert-True (-not $file.HasUnsavedChanges -and $change.Dates.Count -eq 5 -and $change.Unmatched -eq 2 -and
        $rows[0].Cells[4].Value -eq '31.12.2024') 'Preview counts only nonblank Date cells and leaves the collection clean.'
    $apply.Invoke($records, @($change, $true))
    Assert-True ($file.HasUnsavedChanges -and [IO.File]::ReadAllText($path).Contains('31.12.2024') -and
        $rows[0].Cells[4].Value -eq '2024-12-31' -and $rows[2].Cells[4].Value -eq '' -and
        $rows[3].Cells[4].Value -eq '31.02.2025') 'Conversion edits the live dates only and waits for Save before changing the CSV.'
    [void]$file.Save()
    $reopened = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($path)
    $savedRows = $reopened.GetObservableCollectionOfRecords()
    Assert-True ($reopened.Metadata.DateSettings.Format -ceq 'yyyy-MM-dd' -and
        $savedRows[0].Cells[3].Value -eq '2025-04-03' -and $savedRows[0].Cells[4].ComparableValue -eq [DateTime]::new(2024,12,31) -and
        $savedRows[1].Cells[4].ComparableValue -eq [DateTime]::new(2025,1,1)) 'Reopening reads the converted dates with their saved format.'
    $reopened.CollectionOfRecords.AddEmptyRecordToList()
    Assert-True ($savedRows[5].Cells[4].Value -eq [DateTime]::Today.ToString('yyyy-MM-dd', $invariant)) 'Autofill uses the same format after conversion.'
    $records.DeleteColumnAt(1)
    Assert-True ($records.DefaultDateColumn -eq $columns[3] -and $grid.Columns[3].SortMemberPath -eq 'Cells[3].ComparableValue') 'Removing an earlier field updates sort paths and retains the chosen column.'
    $manager.ChangeColumnDataType($columns[3], 'String')
    Assert-True ($null -eq $records.DefaultDateColumn -and -not $file.Metadata.DateSettings.DefaultDateIsToday) 'Applying a non-date type clears autofill.'
    [void]$file.RevertChanges()
    Assert-True ($records.DefaultDateColumn -eq $columns[4] -and $file.Metadata.DateSettings.DefaultDateIsToday -and
        -not $file.HasUnsavedChanges) 'Revert reloads saved date preferences and column types.'
    $file.SetCompanionStorage($false)
    $records.AddEmptyRecordToList()
    Assert-True ($rows[$rows.Count - 1].Cells[4].Value -eq '') 'Turning JSON off stops autofill.'

    [IO.File]::WriteAllText($path, "Title,Watch date`r`nLegacy,14/01/2024`r`n")
    [IO.File]::WriteAllText($json, '{"collectionType":"Films","dateSettings":{"format":"invalid"}}')
    $file = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($path)
    Assert-True ($file.CollectionOfRecords.DefaultDateColumn.Header -eq 'Watch date' -and
        $file.GetObservableCollectionOfRecords()[0].Cells[2].ComparableValue -eq [DateTime]::new(2024,1,14)) 'Legacy headers and unsupported formats use the original day-first default.'
    $prefs = $file.Metadata.DateSettings
    foreach ($format in [WatchedFilmsTracker.Source.Models.DateSettings]::Formats) {
        $prefs.Format = $format
        $sample = [DateTime]::new(2024,2,29)
        Assert-True ($prefs.ParseDate($prefs.FormatDate($sample)) -eq $sample) "The $format format round-trips a leap day."
    }
}
finally {
    [IO.File]::Delete($path)
    [IO.File]::Delete($json)
    [IO.Directory]::Delete($root)
}
