param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\previews')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
$assemblyPathResolved = (Resolve-Path -LiteralPath $AssemblyPath).Path
$binPath = Split-Path -Parent $assemblyPathResolved
$env:PATH = (Join-Path $binPath 'runtimes\win-x64\native') + [IO.Path]::PathSeparator + $env:PATH
$assembly = [Reflection.Assembly]::LoadFrom($assemblyPathResolved)
# PowerShell owns the default WPF resource assembly; use the app's pack resources for this test host.
[Windows.Application].GetField('_resourceAssembly', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $assembly)
[Threading.SynchronizationContext]::SetSynchronizationContext(
    [Windows.Threading.DispatcherSynchronizationContext]::new([Windows.Threading.Dispatcher]::CurrentDispatcher))

function Pump-Dispatcher {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(30)
    $timer.Add_Tick({ $timer.Stop(); $frame.Continue = $false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}

function Save-Visual([Windows.FrameworkElement]$Visual, [int]$Width, [string]$Path,
                     [double]$ViewportHeight = [double]::PositiveInfinity) {
    # Expander templates/data-bound children may settle after the first offscreen layout pass.
    for ($pass = 0; $pass -lt 3; $pass++) {
        Pump-Dispatcher
        $Visual.InvalidateMeasure()
        $Visual.Measure([Windows.Size]::new($Width, $ViewportHeight))
        $height = if ([double]::IsInfinity($ViewportHeight)) {
            [int][Math]::Ceiling($Visual.DesiredSize.Height)
        } else { $ViewportHeight }
        $Visual.Arrange([Windows.Rect]::new(0, 0, $Width, $height))
        $Visual.UpdateLayout()
    }
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
        $Width, $height, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $background = [Windows.Media.DrawingVisual]::new()
    $context = $background.RenderOpen()
    $context.DrawRectangle([Windows.Media.Brushes]::White, $null, [Windows.Rect]::new(0, 0, $Width, $height))
    $context.Close()
    $bitmap.Render($background)
    $bitmap.Render($Visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create($Path)
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
    Write-Output "$Path ($Width x $height)"
}

function Get-VisualDescendants([Windows.DependencyObject]$Visual) {
    for ($index = 0; $index -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Visual); $index++) {
        $child = [Windows.Media.VisualTreeHelper]::GetChild($Visual, $index)
        Write-Output $child
        Get-VisualDescendants $child
    }
}

[void][IO.Directory]::CreateDirectory($OutputDirectory)
[WatchedFilmsTracker.Source.Managers.SettingsManager]::LoadDefaultSettings()
$films = [WatchedFilmsTracker.Source.Models.CommonCollections]::GetCommonCollectionByName('Films')
$file = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($films)
$file.Metadata.StatisticsSettings.LoadOnOpen = $false
$file.Metadata.StoreInJson = $true
foreach ($name in @('Count by release year', 'Count by watched year', 'Average rating')) {
    $definition = [WatchedFilmsTracker.Source.Statistics.StatisticDefinition]::new()
    $definition.Name = $name
    $definition.Sql = 'SELECT COUNT(*) AS total FROM records'
    $file.Metadata.Statistics.Add($definition)
}
$panel = [WatchedFilmsTracker.Source.Views.StatisticsPanel]::new()
$panel.ShowCollection($file)
$panel.FindName('StatisticsEditorExpander').IsExpanded = $true
$deleted = [WatchedFilmsTracker.Source.Models.DeletedStatistic]::new()
$deleted.Definition.Name = 'Count by collection type'
$deleted.Definition.Sql = 'SELECT COUNT(*) AS total FROM records'
$file.Metadata.RecentlyDeletedStatistics.Add($deleted)
$table = [Data.DataTable]::new()
[void]$table.Columns.Add('Release year', [int])
[void]$table.Columns.Add('Count', [int])
[void]$table.Rows.Add(1994, 12)
[void]$table.Rows.Add(2001, 8)
[void]$table.Rows.Add(2024, 17)
$panel.DataContext.Results.Add([WatchedFilmsTracker.Source.Statistics.StatisticReportResult]::new(
    'Count by release year', $table.DefaultView))
$border = [Windows.Controls.Border]::new()
$border.Background = [Windows.Media.Brushes]::White
$border.Padding = [Windows.Thickness]::new(8)
$border.Child = $panel
try {
    Save-Visual $border 340 (Join-Path $OutputDirectory 'statistics-panel-preview.png')
    $errorText = Get-VisualDescendants $panel | Where-Object { $_ -is [Windows.Controls.TextBlock] -and $_.Name -eq 'StatisticErrorText' } | Select-Object -First 1
    if ($null -eq $errorText -or $errorText.Visibility -ne [Windows.Visibility]::Collapsed) {
        throw 'Successful result tables must collapse the error text to remove its top gap.'
    }
    Write-Output 'PASS: Successful result tables collapse the empty error text above the grid.'
    $panel.FindName('StatisticsEditorExpander').IsExpanded = $false
    Save-Visual $border 340 (Join-Path $OutputDirectory 'statistics-panel-folded-preview.png')
    $emptyFile = [WatchedFilmsTracker.Source.ManagingRecords.CollectionFile]::new($films)
    $emptyFile.Metadata.StoreInJson = $true
    $panel.ShowCollection($emptyFile)
    Save-Visual $border 340 (Join-Path $OutputDirectory 'statistics-empty-preview.png')
}
finally {
    $panel.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
}

$originalLocation = (Get-Location).Path
$originalDirectory = [Environment]::CurrentDirectory
$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$testRoot = [string](Join-Path ([IO.Path]::GetTempPath()) ('WatchedFilmsTrackerPreview-' + [Guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($testRoot)
$csvPath = [string](Join-Path $testRoot 'My films.csv')
$jsonPath = [IO.Path]::ChangeExtension($csvPath, '.metadata.json')
$window = $null
try {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Fixtures\Collections\films-basic.csv') -Destination $csvPath
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Fixtures\Collections\films-basic.metadata.json') -Destination $jsonPath
    Set-Location -LiteralPath $testRoot
    [Environment]::CurrentDirectory = $testRoot
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $testRoot)
    $window = [WatchedFilmsTracker.Source.Views.MainWindow]::new()
    $managerType = $assembly.GetType('WatchedFilmsTracker.Source.Managers.OpenedFilesManager', $true)
    $managerType::CreateNewCollectionFile($csvPath)
    $window.FindName('TabControlMainWindow').SelectedIndex = 0
    $window.FindName('FileInformationTab').IsSelected = $true
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($window.FindName('CollectionStatisticsPanel').DataContext.IsBusy) {
        if ($timer.Elapsed.TotalSeconds -gt 30) { throw 'Timed out waiting for sample statistics.' }
        Pump-Dispatcher
    }
    # Render children before the window assigns their offsets in the main grid.
    Save-Visual $window.FindName('SidebarTabs') 340 (Join-Path $OutputDirectory 'file-information-preview.png')
    $window.FindName('TextBoxFilePath').Text = 'C:\Collections with spaces\' + ('longfolder' * 8) + '\My films.csv'
    $window.FindName('TextBoxCompanionPath').Text = 'C:\Collections with spaces\' + ('longfolder' * 8) + '\My films.metadata.json'
    Save-Visual $window.FindName('RightSidebar') 340 (Join-Path $OutputDirectory 'sidebar-preview.png') 635
    $window.FindName('TextBoxFilePath').Text = 'C:\Collections\My films.csv'
    $window.FindName('TextBoxCompanionPath').Text = 'C:\Collections\My films.metadata.json'
    Save-Visual $window.Content 1230 (Join-Path $OutputDirectory 'main-window-preview.png') 760
    $window.FindName('SettingsTab').IsSelected = $true
    Save-Visual $window.Content 1008 (Join-Path $OutputDirectory 'settings-preview.png') 661
    $folderDialog = [WatchedFilmsTracker.Source.Views.StorageFolderDialog]::new($true)
    Save-Visual $folderDialog.Content 414 (Join-Path $OutputDirectory 'collections-dialog-preview.png')
    $window.FindName('SettingsScrollViewer').ScrollToVerticalOffset(124)
    Save-Visual $window.Content 1600 (Join-Path $OutputDirectory 'storage-settings-preview.png') 760
    $window.FindName('FilePreferencesTab').IsSelected = $true
    Save-Visual $window.Content 844 (Join-Path $OutputDirectory 'file-preferences-preview.png') 510
    $records = $window.CurrentWorkingFile().CollectionOfRecords
    $preview = $records.GetType().GetMethod('PreviewDateFormatChange', [Reflection.BindingFlags]'Instance,NonPublic')
    $change = $preview.Invoke($records, @('yyyy-MM-dd'))
    $dialog = [Activator]::CreateInstance([WatchedFilmsTracker.Source.Views.DateFormatDialog],
        [Reflection.BindingFlags]'NonPublic,Instance', $null, @($change), $null)
    Save-Visual $dialog.Content 424 (Join-Path $OutputDirectory 'date-format-dialog-preview.png')
}
finally {
    if ($window -ne $null) {
        $window.FindName('CollectionStatisticsPanel').RaiseEvent(
            [Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent))
    }
    Set-Location -LiteralPath $originalLocation
    [Environment]::CurrentDirectory = $originalDirectory
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $originalBase)
    $resolvedRoot = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolvedRoot.StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing cleanup outside the system temporary directory.'
    }
    foreach ($path in @($csvPath, $jsonPath)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $resolvedRoot
}
