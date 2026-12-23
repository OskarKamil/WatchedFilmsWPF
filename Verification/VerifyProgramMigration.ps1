param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
$version = $assembly.GetType('WatchedFilmsTracker.Source.ProgramInformation', $true)::Version
$settings = [WatchedFilmsTracker.Source.Managers.SettingsManager]
$folders = $assembly.GetType('WatchedFilmsTracker.Source.Managers.StorageFolders', $true)
$historyFolder = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.FileChangesSnapshotService', $true).
    GetMethod('HistoryFolder', [Reflection.BindingFlags]'Static,NonPublic')

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

function Read-TestSettings {
    $settings::LoadDefaultSettings()
    $warning = $settings::LoadSettingsFromConfigFile()
    if ($warning) { throw $warning }
}

$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$originalDirectory = [Environment]::CurrentDirectory
$root = [IO.Directory]::CreateTempSubdirectory('WatchedFilmsTrackerUpgrade-').FullName
try {
    [Environment]::CurrentDirectory = $root
    $decoy = Join-Path $root 'ExampleFile.csv'
    [IO.File]::WriteAllText($decoy, 'working directory')
    $program = [IO.Directory]::CreateDirectory((Join-Path $root 'program')).FullName
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $program)
    $config = Join-Path $program 'settings.conf'
    $example = Join-Path $program 'examplefile.csv'
    $legacyCollections = [IO.Directory]::CreateDirectory((Join-Path $program 'MyData')).FullName
    $snapshots = [IO.Directory]::CreateDirectory((Join-Path $program 'filesSnapshot')).FullName
    $collections = Join-Path $program 'MyCollections'
    $destination = Join-Path $collections 'Snapshots'
    $legacyCollection = Join-Path $legacyCollections 'ExampleFile.csv'
    $collection = Join-Path $collections 'ExampleFile.csv'
    [IO.File]::WriteAllText($legacyCollection, 'collection')
    [IO.File]::WriteAllText((Join-Path $legacyCollections 'ExampleFile.metadata.json'), '{}')
    [IO.File]::WriteAllText($example, 'old sample')
    [IO.File]::WriteAllText((Join-Path $snapshots 'snapshot_20241107_121314.txt'), 'old snapshot')
    [void][IO.Directory]::CreateDirectory((Join-Path $snapshots 'nested'))
    [IO.File]::WriteAllText((Join-Path $snapshots 'nested\notes.txt'), 'nested content')
    $oldHistory = $historyFolder.Invoke($null, @([string]$snapshots, [string]$legacyCollection))
    [void][IO.Directory]::CreateDirectory($oldHistory)
    [IO.File]::WriteAllText((Join-Path $oldHistory 'snapshot.csv'), 'history')

    Read-TestSettings
    Assert-True (-not [IO.File]::Exists($config) -and $settings::CollectionsFolder -eq '' -and
        $settings::CustomSnapshotsFolder -eq '' -and [IO.File]::Exists($example) -and
        [IO.Directory]::Exists($snapshots) -and [IO.File]::Exists($legacyCollection)) 'A fresh install leaves even similarly named files alone.'
    $settings::SaveToConfFile()
    Assert-True ([IO.File]::ReadAllLines($config) -ccontains "program_version = $version") 'The first regular save records the running build version.'

    [IO.File]::WriteAllLines($config, [string[]]@('AutoSave = True', 'ScrollLastPosition = False',
        'WindowWidth = 1080,5', "LastPath = $legacyCollection"))
    Read-TestSettings
    $lines = [IO.File]::ReadAllLines($config)
    Assert-True ($settings::CollectionsFolder -eq $collections -and $folders::Current.Snapshots -eq $destination -and
        $lines -ccontains "program_version = $version" -and $lines -contains "collections_folder = $collections" -and
        $lines -contains 'custom_snapshots_folder = ' -and $settings::CustomSnapshotsFolder -eq '') 'The upgrade persists MyCollections with automatic Snapshots.'
    Assert-True (-not [IO.Directory]::Exists($legacyCollections) -and [IO.File]::Exists($collection) -and
        [IO.File]::Exists((Join-Path $collections 'ExampleFile.metadata.json'))) 'MyData is renamed to MyCollections with its files and companions.'
    Assert-True (-not [IO.Directory]::Exists($snapshots) -and
        [IO.File]::ReadAllText((Join-Path $destination 'snapshot_20241107_121314.txt')) -ceq 'old snapshot' -and
        [IO.File]::ReadAllText((Join-Path $destination 'nested\notes.txt')) -ceq 'nested content') 'filesSnapshot moves intact to MyCollections\Snapshots.'
    $newHistory = $historyFolder.Invoke($null, @([string]$destination, [string]$collection))
    Assert-True ([IO.File]::ReadAllText((Join-Path $newHistory 'snapshot.csv')) -ceq 'history') 'Per-file snapshot history follows the renamed collection path.'
    Assert-True (-not [IO.File]::Exists($example) -and [IO.File]::ReadAllText($collection) -ceq 'collection' -and
        [IO.File]::ReadAllText($decoy) -ceq 'working directory') 'Only the sample beside the executable is deleted.'
    Read-TestSettings
    Assert-True ($settings::AutoSave -and -not $settings::ScrollLastPosition -and $settings::WindowWidth -eq 1080.5 -and
        $settings::SessionFilePaths[0] -eq $collection -and $settings::LastPath -eq $collection -and
        $settings::ActiveSessionFilePath -eq $collection -and $folders::Current.Snapshots -eq $destination) '0.14 preferences and redirected session paths survive a restart.'

    $settings::CollectionsFolder = $root
    $settings::CustomSnapshotsFolder = ''
    $settings::SaveToConfFile()
    [IO.File]::WriteAllText($example, 'new file')
    [void][IO.Directory]::CreateDirectory($snapshots)
    [void][IO.Directory]::CreateDirectory($legacyCollections)
    $before = [IO.File]::ReadAllText($config)
    Read-TestSettings
    Assert-True ($settings::CollectionsFolder -eq $root -and $settings::CustomSnapshotsFolder -eq '' -and
        [IO.Directory]::Exists($legacyCollections) -and [IO.Directory]::Exists($snapshots) -and [IO.File]::ReadAllText($example) -ceq 'new file' -and
        [IO.File]::ReadAllText($config) -ceq $before) 'Later launches preserve new files and the chosen settings.'
    foreach ($tag in '0.15', '0.15.0-beta.1', '0.15.0', '1.0.0', 'unknown') {
        [IO.File]::WriteAllText($config, "program_version = $tag")
        Read-TestSettings
        Assert-True ([IO.Directory]::Exists($legacyCollections) -and [IO.Directory]::Exists($snapshots) -and [IO.File]::Exists($example) -and
            $settings::CollectionsFolder -eq '') "Version $tag does not trigger cleanup."
    }

    $occupied = [IO.Directory]::CreateDirectory((Join-Path $legacyCollections 'Snapshots')).FullName
    [IO.File]::WriteAllText((Join-Path $occupied 'keep.txt'), 'already here')
    $history = Join-Path $snapshots 'backup.csv'
    [IO.File]::WriteAllText($history, 'second tree')
    [IO.File]::WriteAllLines($config, [string[]]@('program_version = 0.14.0', "last_path = $history"))
    $lock = [IO.File]::Open($config, 'Open', 'Read', 'Read')
    try {
        $settings::LoadDefaultSettings()
        $warning = $settings::LoadSettingsFromConfigFile()
    } finally { $lock.Dispose() }
    Assert-True ($warning -and [IO.File]::Exists($history) -and $settings::CollectionsFolder -eq '' -and
        [IO.Directory]::Exists($occupied) -and -not [IO.Directory]::Exists("$collections (2)") -and
        $settings::LastPath -eq $history) 'A failed config replacement rolls back both folder renames and settings.'
    $settings::SaveToConfFile()
    Assert-True ([IO.File]::ReadAllLines($config) -contains 'program_version = 0.14.0') 'A normal save after failure leaves the upgrade pending.'
    Read-TestSettings
    $moved = $folders::Current.Snapshots
    Assert-True ($settings::CollectionsFolder -eq "$collections (2)" -and $moved -eq (Join-Path "$collections (2)" 'Snapshots (2)') -and
        [IO.File]::ReadAllText((Join-Path "$collections (2)" 'Snapshots\keep.txt')) -ceq 'already here' -and
        [IO.File]::ReadAllText((Join-Path $destination 'nested\notes.txt')) -ceq 'nested content' -and
        $settings::LastPath -eq (Join-Path $moved 'backup.csv') -and
        [IO.File]::ReadAllText($settings::SessionFilePaths[0]) -ceq 'second tree') 'A retry keeps both trees separate and redirects the saved session.'

    $partial = [IO.Directory]::CreateDirectory((Join-Path $root 'partial')).FullName
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $partial)
    $config = Join-Path $partial 'settings.conf'
    $example = Join-Path $partial 'ExampleFile.csv'
    [IO.File]::WriteAllText($config, "LastPath = $example")
    [IO.File]::WriteAllText($example, 'locked')
    $lock = [IO.File]::Open($example, 'Open', 'Read', 'Read')
    try {
        $settings::LoadDefaultSettings()
        $warning = $settings::LoadSettingsFromConfigFile()
    } finally { $lock.Dispose() }
    Assert-True ($warning -and [IO.File]::Exists($example)) 'A locked sample produces a warning.'
    Read-TestSettings
    Assert-True (-not [IO.File]::Exists($example) -and $settings::SessionFilePaths.Count -eq 0 -and
        $settings::LastPath -eq '' -and $settings::ActiveSessionFilePath -eq '' -and
        @(Get-ChildItem -LiteralPath $partial -Directory).Count -eq 0) 'Cleanup also works without folders and forgets the deleted sample.'
    $snapshots = [IO.Directory]::CreateDirectory((Join-Path $partial 'filesSnapshot')).FullName
    [IO.File]::WriteAllText($config, 'program_version = 0.14')
    Read-TestSettings
    Assert-True ($settings::CollectionsFolder -eq '' -and $settings::CustomSnapshotsFolder -eq (Join-Path $partial 'Snapshots') -and
        [IO.Directory]::Exists($folders::Current.Snapshots) -and -not [IO.Directory]::Exists($snapshots)) 'Standalone filesSnapshot is renamed to Snapshots beside the executable.'
    [void][IO.Directory]::CreateDirectory((Join-Path $partial 'MyData'))
    $collections = Join-Path $partial 'MyCollections'
    [IO.File]::WriteAllText($config, 'program_version = ')
    Read-TestSettings
    Assert-True ($settings::CollectionsFolder -eq $collections -and [IO.Directory]::Exists($collections) -and
        $settings::CustomSnapshotsFolder -eq '' -and $folders::Current.Snapshots -eq (Join-Path $collections 'Snapshots') -and
        [IO.Directory]::Exists((Join-Path $partial 'Snapshots'))) 'MyData alone becomes MyCollections without moving an existing Snapshots folder.'
    $custom = [IO.Directory]::CreateDirectory((Join-Path $partial 'MyData Archive')).FullName
    $customSnapshots = [IO.Directory]::CreateDirectory((Join-Path $partial 'filesSnapshot Backup')).FullName
    [IO.File]::WriteAllLines($config, [string[]]@("collections_folder = $custom", "custom_snapshots_folder = $customSnapshots"))
    Read-TestSettings
    Assert-True ($settings::CollectionsFolder -eq $custom -and [IO.Directory]::Exists($custom) -and
        $settings::CustomSnapshotsFolder -eq $customSnapshots -and [IO.Directory]::Exists($customSnapshots)) 'Custom folder names are left alone.'
}
finally {
    [Environment]::CurrentDirectory = $originalDirectory
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $originalBase)
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($root).StartsWith('WatchedFilmsTrackerUpgrade-')) {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
