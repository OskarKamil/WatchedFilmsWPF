param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

$reader = [Activator]::CreateInstance($assembly.GetType('WatchedFilmsTracker.Source.Persistence.Csv.CsvReader', $true))
$writer = [Activator]::CreateInstance($assembly.GetType('WatchedFilmsTracker.Source.Persistence.Csv.CsvWriter', $true))
$store = [Activator]::CreateInstance($assembly.GetType('WatchedFilmsTracker.Source.Persistence.CollectionFileStore', $true))
$testRoot = [string](Join-Path ([IO.Path]::GetTempPath()) ('WatchedFilmsTrackerDelimiters-' + [Guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($testRoot)
$path = [string](Join-Path $testRoot 'collection.csv')
$jsonPath = [IO.Path]::ChangeExtension($path, '.metadata.json')
try {
    $rows = [Collections.Generic.List[Collections.Generic.IEnumerable[string]]]::new()
    $rows.Add([string[]]@('1', '  spaces preserved  ', "Comma, semicolon; pipe| and tab`t", "a `"quote`"", "first`r`nsecond", '', 'A-12'))
    $snapshot = [WatchedFilmsTracker.Source.Models.CollectionDataSnapshot]::new(
        [string[]]@('#', 'Title', 'Punctuation', 'Quote', 'Multiline', 'Empty', '#'), $rows, [int[]]@(0))
    foreach ($option in [WatchedFilmsTracker.Source.Models.DelimiterOptions]::All) {
        $writer.Write($path, $snapshot, $option.Value)
        $data = $reader.Read($path)
        Assert-True ($reader.DetectDelimiter($path) -eq $option.Value) "$($option.DisplayName): detects the saved delimiter."
        Assert-True ($data.Columns.Count -eq 6 -and $data.Columns[0] -eq 'Title' -and
            $data.Columns[5] -eq '#' -and $data.Rows[0][5] -eq 'A-12') "$($option.DisplayName): omits only the generated # and preserves the real # column."
        Assert-True ($data.Rows[0][0] -eq '  spaces preserved  ' -and $data.Rows[0][1] -eq "Comma, semicolon; pipe| and tab`t") "$($option.DisplayName): round-trips spaces and embedded delimiters."
        Assert-True ($data.Rows[0][2] -eq "a `"quote`"" -and $data.Rows[0][3] -eq "first`r`nsecond" -and $data.Rows[0][4] -eq '') "$($option.DisplayName): round-trips escaped quotes, multiline and empty fields."
    }

    [WatchedFilmsTracker.Source.Managers.SettingsManager]::LoadDefaultSettings()
    [WatchedFilmsTracker.Source.Managers.SettingsManager]::FileSnapshotsEnabled = $false
    $file = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($path)
    $before = $file.CreateStatisticsSnapshot()
    $file.Delimiter = ';'
    $after = $file.CreateStatisticsSnapshot()
    Assert-True ($after.Rows.Count -eq $before.Rows.Count -and $after.Rows[0][1] -eq $before.Rows[0][1]) 'Changing the delimiter preserves live datasource values.'
    Assert-True $file.HasUnsavedChanges 'Changing the delimiter marks the collection unsaved.'
    $file.Metadata.StoreInJson = $true
    [void]$file.Save()
    $saved = [IO.File]::ReadAllText($jsonPath) | ConvertFrom-Json
    Assert-True ($saved.delimiter -eq ';') 'Selected delimiter is stored in the JSON companion.'
    $reopened = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($path)
    Assert-True ($reopened.Delimiter -eq ';' -and $reopened.CreateStatisticsSnapshot().Rows[0][1] -eq $before.Rows[0][1]) 'Reopening honors the saved delimiter and record data.'

    $grid = $reopened.DataGrid
    $manager = $reopened.GetDataGridManager()
    $columns = $manager.ColumnsAndDataTypes
    $records = $reopened.GetObservableCollectionOfRecords()
    Assert-True ($columns.Count -eq 7 -and $columns[0].IsGenerated -and -not $columns[6].IsGenerated -and
        $grid.Columns[6].Header -eq '#' -and -not $grid.Columns[6].IsReadOnly -and
        $records[0].Cells[6].Value -eq 'A-12') 'Saving and reopening regenerates one row number and keeps the editable # field.'
    Assert-True ($grid.Columns[0].IsReadOnly -and -not $grid.Columns[0].CanUserReorder -and
        $grid.Columns[0].IsFrozen -and $grid.Columns[0].CanUserSort -and
        $grid.Columns[0].SortMemberPath -eq 'Cells[0].ComparableValue') 'Row numbers stay first, read-only and numerically sortable.'

    $manager.RenameColumnAt(0, 'Changed')
    $manager.RemoveColumnAt(0)
    $reopened.CollectionOfRecords.DeleteColumnAt(0)
    $columns[0].SelectedCellDataType = 'Date'
    $manager.ChangeDataTypeAllColumns('String')
    Assert-True (-not $reopened.HasUnsavedChanges -and $grid.Columns.Count -eq 7 -and
        $grid.Columns[0].Header -eq '#' -and $columns[0].SelectedCellDataType -eq 'Number' -and
        $columns[0].CellDataType -eq 'Number' -and $records[0].Cells.Count -eq 7 -and
        $records[0].Cells[0].CellDataType -eq 'Number') 'Direct and bulk changes cannot modify row numbers or mark a clean file dirty.'

    $reopened.CollectionOfRecords.AddRecordFromText('Next;;;;;B-34', ';')
    Assert-True ($records[1].Cells[0].Value -eq '2' -and $records[1].Cells[6].Value -eq 'B-34') 'Appending a record generates its number without consuming CSV fields.'
    $reopened.CollectionOfRecords.DeleteRecordFromList($records[0])
    Assert-True ($records[0].Cells[0].Value -eq '1' -and $records[0].Cells[6].Value -eq 'B-34') 'Deleting a row renumbers only the generated column.'
    $manager.RenameColumnAt(6, 'Reference')
    Assert-True ($grid.Columns[6].Header -eq 'Reference') 'The real # column can be renamed.'
    $reopened.CollectionOfRecords.DeleteColumnAt(6)
    Assert-True ($columns.Count -eq 6 -and $records[0].Cells.Count -eq 6) 'The real column can be removed.'

    foreach ($number in 2..11) { $reopened.CollectionOfRecords.AddRecordFromText("Record $number", ';') }
    $grid.Items.SortDescriptions.Add([ComponentModel.SortDescription]::new($grid.Columns[0].SortMemberPath, 'Descending'))
    Assert-True ($grid.Items[0].Cells[0].Value -eq '11' -and $grid.Items[1].Cells[0].Value -eq '10' -and
        $records[0].Cells[0].Value -eq '1') 'Row numbers sort numerically while the collection keeps its original order.'
}
finally {
    $resolvedRoot = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolvedRoot.StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing cleanup outside the system temporary directory.'
    }
    foreach ($filePath in @($path, $jsonPath)) {
        if (Test-Path -LiteralPath $filePath) { Remove-Item -LiteralPath $filePath }
    }
    Remove-Item -LiteralPath $resolvedRoot
}
