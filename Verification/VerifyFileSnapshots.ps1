param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
[Windows.Application].GetField('_resourceAssembly', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $assembly)
$manager = $assembly.GetType('WatchedFilmsTracker.Source.Managers.OpenedFilesManager', $true)
$settings = [WatchedFilmsTracker.Source.Managers.SettingsManager]

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

function Get-FileBytes([string]$Path) {
    [Convert]::ToBase64String([IO.File]::ReadAllBytes($Path))
}

function Get-SnapshotFiles {
    Get-ChildItem -LiteralPath $snapshots -File -Recurse -Filter 'snapshot_*.csv'
}

$originalDirectory = [Environment]::CurrentDirectory
$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$root = [IO.Directory]::CreateTempSubdirectory('WatchedFilmsTrackerSnapshots-').FullName
$appDirectory = Join-Path $root 'program'
$snapshots = Join-Path $appDirectory 'filesSnapshot'
$window = $null
try {
    [void][IO.Directory]::CreateDirectory($appDirectory)
    [Environment]::CurrentDirectory = $root
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $appDirectory)
    [IO.File]::WriteAllLines((Join-Path $root 'settings.conf'),
        [string[]]@('file_snapshots_enabled = invalid', 'snapshots_per_file = -1'))
    $window = [WatchedFilmsTracker.Source.Views.MainWindow]::new()
    $toggle = $window.FindName('FileSnapshotsCheckBox')
    $limit = $window.FindName('SnapshotsPerFileTextBox')
    Assert-True ($toggle.IsChecked -and $limit.Text -eq '5') 'Invalid configuration falls back to five snapshots per file, enabled.'
    $limit.Text = '2'
    foreach ($invalid in @('0', '-1', '2.5', '12abc', '2147483648', '')) {
        $limit.Text = $invalid
        $limit.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.UIElement]::LostFocusEvent))
        Assert-True ($limit.Text -eq '2' -and $settings::SnapshotsPerFile -eq 2) "Invalid input '$invalid' preserves the last positive count."
    }

    $draft = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new(
        [WatchedFilmsTracker.Source.Models.CommonCollections]::GetCommonCollectionByName('Films'))
    $draft.SaveFileAtLocation((Join-Path $root 'draft.csv'))
    $draft.SetCompanionStorage($true)
    Assert-True (-not [IO.Directory]::Exists($snapshots)) 'First saves and JSON-only changes create no snapshots.'

    $files = foreach ($name in @('first', 'second')) {
        $parent = [IO.Directory]::CreateDirectory((Join-Path $root $name))
        $path = [IO.Path]::Combine($parent.FullName, 'films.csv')
        [IO.File]::WriteAllText($path, "Title,Year`n$name,2000`n")
        [void]$manager.GetMethod('CreateNewCollectionFile').Invoke($null, @($path))
        $file = $window.CurrentWorkingFile()
        $file.GetObservableCollectionOfRecords()[0].Cells[1].Value = "Edited $name"
        $file
    }
    $first, $second = $files
    $firstBefore = Get-FileBytes $first.Filepath
    $secondBefore = Get-FileBytes $second.Filepath

    # A file occupying the backup folder forces a failure without changing any permissions.
    [IO.File]::WriteAllText($snapshots, 'blocked')
    $blocked = $false
    try { $first.SaveFileAtLocation($first.Filepath) }
    catch [IO.IOException] { $blocked = $true }
    Assert-True ($blocked -and $first.HasUnsavedChanges -and (Get-FileBytes $first.Filepath) -ceq $firstBefore -and
        @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.tmp').Count -eq 0) 'Backup failure preserves the original bytes, pending edits and clean working directory.'
    [IO.File]::Delete($snapshots)

    $window.FindName('buttonSaveAll').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $copies = @(Get-SnapshotFiles)
    $firstCopy = $copies | Where-Object { (Get-FileBytes $_.FullName) -ceq $firstBefore }
    $secondCopy = $copies | Where-Object { (Get-FileBytes $_.FullName) -ceq $secondBefore }
    Assert-True ($copies.Count -eq 2 -and $firstCopy -and $secondCopy -and
        $firstCopy.DirectoryName -ne $secondCopy.DirectoryName -and -not $first.HasUnsavedChanges -and
        -not $second.HasUnsavedChanges) 'Save All backs up the exact previous bytes of both same-named files independently.'

    $unrelated = Join-Path $firstCopy.DirectoryName 'snapshot_notes.csv'
    [IO.File]::WriteAllText($unrelated, 'unrelated')
    $versions = foreach ($index in 1..4) {
        Get-FileBytes $first.Filepath
        $first.GetObservableCollectionOfRecords()[0].Cells[1].Value = "Version $index"
        if (-not $first.Save()) { throw 'Save failed.' }
    }
    $retained = @(Get-ChildItem -LiteralPath $firstCopy.DirectoryName -File | Where-Object FullName -ne $unrelated |
        Sort-Object Name | ForEach-Object { Get-FileBytes $_.FullName })
    Assert-True ($retained.Count -eq 2 -and $retained[0] -ceq $versions[-2] -and $retained[1] -ceq $versions[-1] -and
        [IO.File]::Exists($secondCopy.FullName) -and [IO.File]::Exists($unrelated)) 'Rapid saves keep the newest two previous versions and leave other files alone.'

    $toggle.IsChecked = $false
    $toggle.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.CheckBox]::ClickEvent))
    $history = @(Get-SnapshotFiles | Sort-Object FullName).FullName
    $first.GetObservableCollectionOfRecords()[0].Cells[1].Value = 'Disabled'
    Assert-True ($first.Save() -and -not $limit.IsEnabled -and [IO.File]::ReadAllText($first.Filepath).Contains('Disabled') -and
        -not (Compare-Object $history @(Get-SnapshotFiles).FullName)) 'Disabling snapshots disables the input and saves without changing history.'
    $settings::SaveToConfFile()
    $settings::LoadDefaultSettings()
    $settings::LoadSettingsFromConfigFile()
    Assert-True (-not $settings::FileSnapshotsEnabled -and $settings::SnapshotsPerFile -eq 2) 'Both preferences survive reloading settings.'

    $toggle.IsChecked = $true
    $toggle.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.CheckBox]::ClickEvent))
    $limit.Text = '1'
    $settings::AutoSave = $true
    $beforeClose = Get-FileBytes $second.Filepath
    $second.GetObservableCollectionOfRecords()[0].Cells[1].Value = 'Autosaved'
    $closed = $second.TryToCloseFile()
    $saved = @(Get-ChildItem -LiteralPath $secondCopy.DirectoryName -File)
    Assert-True ($closed -and $saved.Count -eq 1 -and (Get-FileBytes $saved[0].FullName) -ceq $beforeClose) 'Tab autosave honors the reduced limit after re-enabling snapshots.'

    $target = Join-Path $root 'existing.txt'
    [IO.File]::WriteAllText($target, 'Existing Save As destination')
    $draft.SaveFileAtLocation($target)
    $textCopies = @(Get-ChildItem -LiteralPath $snapshots -Recurse -File -Filter '*.txt')
    Assert-True ($textCopies.Count -eq 1 -and [IO.File]::ReadAllText($textCopies[0].FullName) -eq 'Existing Save As destination' -and
        $draft.Filepath -eq $target) 'Overwriting another destination backs up that target and keeps the tab on the chosen path.'

    $localType = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.LocalFilmsFilesService', $true)
    $localType::CreateMyDataFolderIfNotExist()
    foreach ($number in 0..19) {
        $name = if ($number -eq 0) { 'MyFilms.txt' } else { "MyFilms ($number).txt" }
        [IO.File]::WriteAllText((Join-Path $root "MyData/$name"), 'Occupied')
    }
    $local = [Activator]::CreateInstance($localType, @($first))
    $beforeMove = Get-FileBytes $first.Filepath
    $source = $first.Filepath
    $blocked = $false
    try { $localType.GetMethod('MoveOriginalFile', [Reflection.BindingFlags]'Instance,NonPublic').Invoke($local, $null) }
    catch { $blocked = $_.Exception.GetBaseException() -is [IO.IOException] }
    Assert-True ($blocked -and $first.Filepath -eq $source -and (Get-FileBytes $source) -ceq $beforeMove) 'A full local folder cannot cause Move to delete the original.'
}
finally {
    if ($window) {
        $window.FindName('CollectionStatisticsPanel').RaiseEvent(
            [Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
    }
    [Environment]::CurrentDirectory = $originalDirectory
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $originalBase)
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($root).StartsWith('WatchedFilmsTrackerSnapshots-')) {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
