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

$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$root = [IO.Directory]::CreateTempSubdirectory('WatchedFilmsTrackerFolders-').FullName
$program = [IO.Directory]::CreateDirectory((Join-Path $root 'program')).FullName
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
        $window.FindName('SnapshotsFolderText').Text -eq (Join-Path $documents 'WatchedFilmsTracker\Snapshots')) 'Startup leaves collections unset and resolves automatic snapshots in Documents.'

    $manager::CreateEmptyCollectionFile([WatchedFilmsTracker.Source.Models.CommonCollections]::GetCommonCollectionByName('Films'))
    $state = @{ Prompt = $false }
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(30)
    $timer.Add_Tick({
        $dialog = @($window.OwnedWindows | Where-Object { $_ -is [WatchedFilmsTracker.Source.Views.StorageFolderDialog] })[0]
        if ($dialog) {
            $state.Prompt = $dialog.FindName('FolderNameTextBox').Text -ceq 'MyCollections' -and
                $dialog.FindName('DescriptionText').Text.Contains('No collections folder')
            $dialog.Close()
        }
    }.GetNewClosure())
    $timer.Start()
    try {
        $window.FindName('buttonSaveLocally').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    } finally { $timer.Stop() }
    Assert-True ($state.Prompt -and $settings::CollectionsFolder -eq '' -and $window.CurrentWorkingFile().Filepath -eq '' -and
        @(Get-ChildItem -LiteralPath $program).Count -eq 0) 'Cancelling first save leaves settings, the draft and the program folder untouched.'

    $dialog = [WatchedFilmsTracker.Source.Views.StorageFolderDialog]::new($true)
    $name = $dialog.FindName('FolderNameTextBox')
    $button = $dialog.FindName('ChooseLocationButton')
    foreach ($bad in @('', '..', 'C:\elsewhere', 'one/two', 'con.txt', 'LPT1', 'Films.', 'Films ')) {
        $name.Text = $bad
        if ($button.IsEnabled) { throw "Accepted an invalid folder name '$bad'." }
    }
    $name.Text = 'My lists = 2026'
    $original = $folders::ChildFolder($root, $name.Text)
    Assert-True ($button.IsEnabled -and $dialog.FindName('PreviewText').Text.Contains($name.Text) -and
        $original -eq (Join-Path $root 'My lists = 2026')) 'The name is editable and restricted to a single valid child folder.'
    $dialog.Close()

    # Never move the real Documents folder. All moves below have temporary sources and targets.
    Set-TestFolders $original '' $false
    $auto = Join-Path $original 'Snapshots'
    Assert-True ($folders::Current.Snapshots -eq $auto -and [IO.Directory]::Exists($auto)) 'Automatic snapshots follow the newly created folder.'
    $file = $window.CurrentWorkingFile()
    $file.SetCompanionStorage($true)
    $path = Join-Path $original 'Films.csv'
    $file.SaveFileAtLocation($path)
    $file.SaveFileAtLocation($path)
    $file.NotifyMetadataChanged()
    $settings::SessionFilePaths = [string[]]@($path)
    $settings::ActiveSessionFilePath = $path
    $settings::LastPath = $path
    $extra = [IO.Directory]::CreateDirectory((Join-Path $original 'nested')).FullName
    [IO.File]::WriteAllText((Join-Path $extra 'notes.txt'), 'preserve')
    Assert-True ($file.IsInCollectionsFolder() -and -not $window.DataContext.CollectionActions.CanSaveLocally) 'A collection in the chosen directory cannot be saved to that folder twice.'

    $occupied = [IO.Directory]::CreateDirectory((Join-Path $root 'occupied')).FullName
    [IO.File]::WriteAllText((Join-Path $occupied 'Films.csv'), 'untouched')
    foreach ($target in @($occupied, (Join-Path $original 'inside'))) {
        $blocked = $false
        try { Set-TestFolders $target '' $true } catch [IO.IOException] { $blocked = $true }
        Assert-True ($blocked -and $file.Filepath -eq $path -and [IO.File]::Exists($path) -and
            $settings::CollectionsFolder -eq $original -and [IO.File]::ReadAllText((Join-Path $occupied 'Films.csv')) -ceq 'untouched') 'Conflicting and nested moves preserve originals, destinations and settings.'
    }

    $new = Join-Path $root 'relocated'
    $newPath = Join-Path $new 'Films.csv'
    $lock = [IO.File]::Open($config, 'Open', 'Read', 'Read')
    $blocked = $false
    try { Set-TestFolders $new '' $true }
    catch [IO.IOException], [UnauthorizedAccessException] { $blocked = $true }
    finally { $lock.Dispose() }
    Assert-True ($blocked -and [IO.File]::Exists($path) -and -not [IO.Directory]::Exists($new) -and
        $settings::CollectionsFolder -eq $original) 'An unwritable settings file rolls back the move.'

    Set-TestFolders $new '' $true
    Assert-True (-not [IO.Directory]::Exists($original) -and $file.Filepath -eq $newPath -and
        $file.HasUnsavedChanges -and [IO.File]::Exists($file.Metadata.SidecarPath) -and
        $file.Metadata.SidecarPath -eq (Join-Path $new 'Films.metadata.json') -and
        [IO.File]::ReadAllText((Join-Path $new 'nested\notes.txt')) -ceq 'preserve' -and
        $settings::ActiveSessionFilePath -eq $newPath -and $settings::SessionFilePaths[0] -eq $newPath -and
        $window.Title.Contains($newPath)) 'Moving the whole folder preserves companions, nested files, dirty tabs, window title and saved session paths.'
    $file.SaveFileAtLocation($file.Filepath)
    $auto = Join-Path $new 'Snapshots'
    Assert-True (@(Get-ChildItem -LiteralPath $auto -Directory).Count -eq 1 -and
        @(Get-ChildItem -LiteralPath $auto -Recurse -File).Count -eq 2) 'New snapshots continue the moved collection history.'

    $custom = Join-Path $root 'custom\Previous versions'
    Set-TestFolders $new $custom $true
    Assert-True (-not [IO.Directory]::Exists($auto) -and
        @(Get-ChildItem -LiteralPath $custom -Recurse -File).Count -eq 2) 'Choosing a custom location can move the entire existing snapshot tree.'
    $other = Join-Path $root 'another\relocated'
    Set-TestFolders $other $custom $false
    Assert-True ($file.Filepath -eq $newPath -and -not $file.IsInCollectionsFolder() -and
        [IO.File]::Exists($newPath) -and $folders::Current.Snapshots -eq $custom) 'Leaving files in place keeps tabs and custom snapshots independent of the chosen collections folder.'
    $settings::LoadDefaultSettings()
    $settings::LoadSettingsFromConfigFile()
    Assert-True ($settings::CollectionsFolder -eq $other -and $settings::CustomSnapshotsFolder -eq $custom) 'Both custom locations survive restarting.'
    Set-TestFolders $other '' $true
    Assert-True ($settings::CustomSnapshotsFolder -eq '' -and -not [IO.Directory]::Exists($custom) -and
        @(Get-ChildItem -LiteralPath (Join-Path $other 'Snapshots') -Recurse -File).Count -eq 2) 'Returning to automatic storage can move history back under collections.'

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
            @(Get-ChildItem -LiteralPath $back -Recurse -File).Count -eq 3) 'Moving back across drives keeps all nested snapshot files.'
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
