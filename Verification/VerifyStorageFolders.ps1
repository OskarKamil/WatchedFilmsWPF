param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
[Windows.Application].GetField('_resourceAssembly', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $assembly)
$settings = [WatchedFilmsTracker.Source.Managers.SettingsManager]
$folders = $assembly.GetType('WatchedFilmsTracker.Source.Managers.StorageFolders', $true)
$manager = $assembly.GetType('WatchedFilmsTracker.Source.Managers.OpenedFilesManager', $true)

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

function Set-TestFolders([string]$Collections, [string]$Custom, [bool]$Move) {
    $next = [Activator]::CreateInstance($folders, @($Collections, $Custom))
    $next.Apply($folders::Current, $Move)
}

function Invoke-FolderButton([string]$Button, [string]$Selection = '', [string]$MoveChoice = '') {
    $state.Selection = $Selection
    $state.Count = 0
    $state.Prompts = 0
    $state.Choice = $MoveChoice
    $window.FindName($Button).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($state.Count -ne [int](!$Button.StartsWith('Restore'))) { throw "Unexpected picker count for $Button." }
    if ($state.Prompts -ne [int]($MoveChoice.Length -gt 0)) { throw "Unexpected move prompt count for $Button." }
}

$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$root = [IO.Directory]::CreateTempSubdirectory('WatchedFilmsTrackerFolders-').FullName
$program = [IO.Directory]::CreateDirectory((Join-Path $root 'program')).FullName
$auto = Join-Path $program 'Snapshots'
$defaultCollections = Join-Path $program 'MyCollections'
$config = Join-Path $program 'settings.conf'
$window = $null
try {
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $program)
    $window = [WatchedFilmsTracker.Source.Views.MainWindow]::new()
    $window.Opacity = 0
    $window.ShowActivated = $false
    $window.ShowInTaskbar = $false
    $window.Show()
    $documents = [Environment]::GetFolderPath('MyDocuments', 'DoNotVerify')
    Assert-True ($settings::CollectionsFolder -eq '' -and -not $window.FindName('OpenCollectionsFolderButton').IsEnabled -and
        $window.FindName('SnapshotsFolderText').Text -eq $auto -and
        $window.FindName('RestoreCollectionsFolderButton').IsEnabled -and
        -not $window.FindName('RestoreSnapshotsFolderButton').IsEnabled) 'Startup leaves collections unset and resolves Snapshots beside the executable.'

    $manager::CreateEmptyCollectionFile([WatchedFilmsTracker.Source.Models.CommonCollections]::GetCommonCollectionByName('Films'))
    # Exercise the actual buttons and picker settings without opening a native modal window.
    $state = @{}
    $showPicker = $window.GetType().GetProperty('ShowFolderPicker', [Reflection.BindingFlags]'NonPublic,Instance')
    $respond = {
        param($Picker, $Owner)
        $state.Count++
        $state.Initial = $Picker.InitialDirectory
        if ($Owner -ne $window -or $Picker.Multiselect) { throw 'Expected a single-folder picker owned by the main window.' }
        if (!$state.Selection) { return $false }
        $Picker.FolderName = $state.Selection
        return $true
    }.GetNewClosure() -as $showPicker.PropertyType
    $showPicker.SetValue($window, $respond)
    $confirm = $window.GetType().GetProperty('ConfirmMove', [Reflection.BindingFlags]'NonPublic,Instance')
    $decide = {
        param($Owner, $Message)
        $state.Prompts++
        $state.Message = $Message
        if (!$state.Choice) { return [Windows.MessageBoxResult]::Cancel }
        return [Windows.MessageBoxResult]$state.Choice
    }.GetNewClosure() -as $confirm.PropertyType
    $confirm.SetValue($window, $decide)
    foreach ($shortcut in 'buttonSaveLocally', 'buttonOpenLocally', 'buttonOpenLocalFolder') {
        Invoke-FolderButton $shortcut
        Assert-True ($state.Initial -eq $documents -and $settings::CollectionsFolder -eq '' -and
            $window.CurrentWorkingFile().Filepath -eq '' -and @(Get-ChildItem -LiteralPath $program).Count -eq 0) "Cancelling $shortcut on first use leaves settings, the draft and the program folder untouched."
    }

    $original = [IO.Directory]::CreateDirectory((Join-Path $root 'My lists = 2026')).FullName
    $file = $window.CurrentWorkingFile()
    $file.SetCompanionStorage($true)
    $path = Join-Path $original 'Films.csv'
    $file.SaveFileAtLocation($path)
    $file.NotifyMetadataChanged()
    Invoke-FolderButton 'buttonSaveLocally' $original
    Assert-True (-not $file.HasUnsavedChanges -and $file.Filepath -eq $path -and
        @(Get-ChildItem -LiteralPath $auto -Recurse -File).Count -eq 1) 'First use resumes the save when the picked folder already contains the open file.'
    Assert-True ($settings::CollectionsFolder -ceq $original -and $window.FindName('CollectionsFolderText').Text -ceq $original -and
        $folders::Current.Snapshots -eq $auto -and -not [IO.Directory]::Exists((Join-Path $original 'Snapshots')) -and
        -not [IO.Directory]::Exists((Join-Path $original 'MyCollections'))) 'Choosing a folder uses the selected directory and keeps snapshots separate.'
    Invoke-FolderButton 'ChooseCollectionsFolderButton'
    Assert-True ($state.Initial -eq $original -and $settings::CollectionsFolder -eq $original) 'The picker starts in the current folder and cancelling keeps it selected.'
    Invoke-FolderButton 'ChooseCollectionsFolderButton' $original
    $file.NotifyMetadataChanged()
    $settings::SessionFilePaths = [string[]]@($path)
    $settings::ActiveSessionFilePath = $path
    $settings::LastPath = $path
    $extra = [IO.Directory]::CreateDirectory((Join-Path $original 'nested')).FullName
    [IO.File]::WriteAllText((Join-Path $extra 'notes.txt'), 'preserve')
    [IO.File]::WriteAllText((Join-Path $extra '.info'), 'hidden name')
    Assert-True ($file.IsInCollectionsFolder() -and -not $window.DataContext.CollectionActions.CanSaveLocally) 'A collection in the chosen directory cannot be saved to that folder twice.'

    $new = [IO.Directory]::CreateDirectory((Join-Path $root 'occupied')).FullName
    [IO.File]::WriteAllText((Join-Path $new 'Films.csv'), 'untouched')
    [IO.File]::WriteAllText((Join-Path $new 'Films (2).metadata.json'), 'reserved')
    [void][IO.Directory]::CreateDirectory((Join-Path $new 'nested'))
    [IO.File]::WriteAllText((Join-Path $new 'nested\notes.txt'), 'existing notes')
    Invoke-FolderButton 'ChooseCollectionsFolderButton' $new 'Cancel'
    Assert-True ($state.Message.Contains($original) -and $state.Message.Contains($new) -and
        $settings::CollectionsFolder -eq $original -and [IO.File]::Exists($path)) 'Cancel keeps the old location and files.'
    foreach ($target in @($auto, (Join-Path $auto 'inside'), (Join-Path $original 'inside'))) {
        $blocked = $false
        try { Set-TestFolders $target '' $true } catch [IO.IOException] { $blocked = $true }
        Assert-True ($blocked -and $file.Filepath -eq $path -and [IO.File]::Exists($path) -and
            $settings::CollectionsFolder -eq $original -and [IO.File]::ReadAllText((Join-Path $new 'Films.csv')) -ceq 'untouched') 'Overlapping locations preserve originals, destinations and settings.'
    }

    $newPath = Join-Path $new 'Films (3).csv'
    $lock = [IO.File]::Open($config, 'Open', 'Read', 'Read')
    $blocked = $false
    try { Set-TestFolders $new '' $true }
    catch [IO.IOException], [UnauthorizedAccessException] { $blocked = $true }
    finally { $lock.Dispose() }
    Assert-True ($blocked -and [IO.File]::Exists($path) -and @(Get-ChildItem -LiteralPath $new -File -Recurse).Count -eq 3 -and
        $settings::CollectionsFolder -eq $original) 'An unwritable settings file rolls back the merge without touching existing files.'

    Invoke-FolderButton 'ChooseCollectionsFolderButton' $new 'Yes'
    Assert-True (-not [IO.File]::Exists($path) -and $file.Filepath -eq $newPath -and
        $file.HasUnsavedChanges -and [IO.File]::Exists($file.Metadata.SidecarPath) -and
        $file.Metadata.SidecarPath -eq (Join-Path $new 'Films (3).metadata.json') -and
        [IO.File]::ReadAllText((Join-Path $new 'Films.csv')) -ceq 'untouched' -and
        [IO.File]::ReadAllText((Join-Path $new 'Films (2).metadata.json')) -ceq 'reserved' -and
        [IO.File]::ReadAllText((Join-Path $new 'nested\notes.txt')) -ceq 'existing notes' -and
        [IO.File]::ReadAllText((Join-Path $new 'nested\notes (2).txt')) -ceq 'preserve' -and
        [IO.File]::ReadAllText((Join-Path $new 'nested\.info')) -ceq 'hidden name' -and
        $settings::ActiveSessionFilePath -eq $newPath -and $settings::SessionFilePaths[0] -eq $newPath -and
        $settings::LastPath -eq $newPath -and $window.Title.Contains($newPath)) 'Numbering protects existing files and redirects companions, nested files, dirty tabs and session paths.'
    $file.SaveFileAtLocation($file.Filepath)
    Assert-True (@(Get-ChildItem -LiteralPath $auto -Directory).Count -eq 1 -and
        @(Get-ChildItem -LiteralPath $auto -Recurse -File).Count -eq 2) 'New snapshots continue the moved collection history.'

    $custom = [IO.Directory]::CreateDirectory((Join-Path $root 'custom\Previous versions')).FullName
    Invoke-FolderButton 'ChooseSnapshotsFolderButton' $custom 'Yes'
    Assert-True ($settings::CollectionsFolder -eq $new -and $settings::CustomSnapshotsFolder -eq $custom -and
        $window.FindName('RestoreSnapshotsFolderButton').IsEnabled -and
        @(Get-ChildItem -LiteralPath $custom -Recurse -File).Count -eq 2) 'The snapshots picker moves nested history independently of collections.'
    $other = [IO.Directory]::CreateDirectory((Join-Path $root 'another\relocated')).FullName
    Invoke-FolderButton 'ChooseCollectionsFolderButton' $other 'No'
    Assert-True ($file.Filepath -eq $newPath -and -not $file.IsInCollectionsFolder() -and
        [IO.File]::Exists($newPath) -and $folders::Current.Snapshots -eq $custom) 'Leaving files in place keeps tabs and custom snapshots independent of the chosen collections folder.'
    $settings::LoadDefaultSettings()
    $settings::LoadSettingsFromConfigFile()
    Assert-True ($settings::CollectionsFolder -eq $other -and $settings::CustomSnapshotsFolder -eq $custom) 'Both custom locations survive restarting.'
    [void][IO.Directory]::CreateDirectory((Join-Path $other 'empty\nested'))
    Invoke-FolderButton 'RestoreCollectionsFolderButton'
    Assert-True ($settings::CollectionsFolder -eq $defaultCollections -and [IO.Directory]::Exists($defaultCollections) -and
        $folders::Current.Snapshots -eq $custom -and -not $window.FindName('RestoreCollectionsFolderButton').IsEnabled) 'Restoring MyCollections skips the prompt for empty subfolders and leaves custom snapshots alone.'
    [IO.File]::WriteAllText((Join-Path $auto 'backup.csv'), 'previous')
    [IO.File]::WriteAllText((Join-Path $custom 'backup.csv'), 'incoming')
    Invoke-FolderButton 'RestoreSnapshotsFolderButton' '' 'Yes'
    Assert-True ($settings::CustomSnapshotsFolder -eq '' -and $folders::Current.Snapshots -eq $auto -and
        $settings::CollectionsFolder -eq $defaultCollections -and
        [IO.File]::ReadAllText((Join-Path $auto 'backup.csv')) -ceq 'previous' -and
        [IO.File]::ReadAllText((Join-Path $auto 'backup (2).csv')) -ceq 'incoming' -and
        -not [IO.Directory]::Exists((Join-Path $defaultCollections 'Snapshots'))) 'Restore default merges snapshots safely into the separate program folder.'
    $settings::LoadDefaultSettings()
    $settings::LoadSettingsFromConfigFile()
    Assert-True ($settings::CollectionsFolder -eq $defaultCollections -and $folders::Current.Snapshots -eq $auto) 'Both restored defaults survive a restart.'

    # Simulate a legacy explicit setting. Splitting the folders must leave collection files alone.
    $legacy = [IO.Directory]::CreateDirectory((Join-Path $defaultCollections 'Snapshots')).FullName
    [IO.File]::WriteAllText((Join-Path $legacy 'legacy.txt'), 'older snapshot')
    $settings::CustomSnapshotsFolder = $legacy
    $window.GetType().GetMethod('RefreshFolderSettings', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($window, $null)
    Invoke-FolderButton 'RestoreSnapshotsFolderButton' '' 'Yes'
    Assert-True ($settings::CollectionsFolder -eq $defaultCollections -and
        [IO.File]::ReadAllText((Join-Path $auto 'legacy.txt')) -eq 'older snapshot' -and
        -not [IO.File]::Exists((Join-Path $legacy 'legacy.txt'))) 'An explicitly nested snapshot location can be restored to the program directory independently.'
    Invoke-FolderButton 'ChooseCollectionsFolderButton' $other

    $artifacts = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\artifacts'))
    if ([IO.Path]::GetPathRoot($artifacts) -ne [IO.Path]::GetPathRoot($root)) {
        $crossDrive = Join-Path $artifacts ('storage-check-' + [Guid]::NewGuid().ToString('N'))
        $back = Join-Path $root 'returned'
        [IO.File]::WriteAllText((Join-Path $other 'notes.txt'), 'Cross-drive test')
        Set-TestFolders $crossDrive '' $true
        Assert-True (-not [IO.Directory]::Exists($other) -and
            [IO.File]::ReadAllText((Join-Path $crossDrive 'notes.txt')) -ceq 'Cross-drive test') 'A cross-drive move copies and removes the original tree.'
        Set-TestFolders $back '' $true
        Assert-True (-not [IO.Directory]::Exists($crossDrive) -and
            @(Get-ChildItem -LiteralPath $back -Recurse -File).Count -eq 1 -and
            $folders::Current.Snapshots -eq $auto) 'Moving collections back across drives leaves snapshots in place.'
    }
}
finally {
    if ($window) {
        $window.FindName('CollectionStatisticsPanel').RaiseEvent(
            [Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
        $window.Hide()
    }
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $originalBase)
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($root).StartsWith('WatchedFilmsTrackerFolders-')) {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
