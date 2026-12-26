param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, WindowsBase
$assemblyPathResolved = (Resolve-Path -LiteralPath $AssemblyPath).Path
$binPath = Split-Path -Parent $assemblyPathResolved
$env:PATH = (Join-Path $binPath 'runtimes\win-x64\native') + [IO.Path]::PathSeparator + $env:PATH
$assembly = [Reflection.Assembly]::LoadFrom($assemblyPathResolved)
# PowerShell initializes WPF's application resource owner to pwsh before this script runs.
# Override that test-host state so pack URIs resolve against the real application assembly.
[Windows.Application].GetField('_resourceAssembly', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $assembly)
[Threading.SynchronizationContext]::SetSynchronizationContext(
    [Windows.Threading.DispatcherSynchronizationContext]::new([Windows.Threading.Dispatcher]::CurrentDispatcher))

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    Write-Output "PASS: $Message"
}

function Assert-SelectionActions([bool]$Enabled, [string]$Message, [bool]$ColumnEnabled = $Enabled) {
    Assert-True ($window.FindName('buttonDeleteFilmRecord').IsEnabled -eq $Enabled -and
        $window.FindName('buttoRemoveColumn').IsEnabled -eq $ColumnEnabled -and
        $window.FindName('buttoRenameColumn').IsEnabled -eq $ColumnEnabled) $Message
}

function Select-FirstCell($Collection, [int]$ColumnIndex = 0) {
    $grid = $Collection.DataGrid
    $record = $Collection.GetObservableCollectionOfRecords()[0]
    $grid.SelectedCells.Add([Windows.Controls.DataGridCellInfo]::new($record, $grid.Columns[$ColumnIndex]))
}

function Get-CellSearchItem($Grid, [int]$ColumnIndex) {
    $content = $Grid.Columns[$ColumnIndex].GetCellContent($Grid.Items[0])
    $cell = [WatchedFilmsTracker.Source.Views.MainWindow]::FindAncestor[Windows.Controls.DataGridCell]($content)
    # Let WPF handle the right-click selection before opening the menu, without launching a browser.
    $opening = [Activator]::CreateInstance([Windows.Controls.ContextMenuEventArgs],
        [Reflection.BindingFlags]'Instance,NonPublic', $null, @($content, $true, 1.0, 1.0), $null)
    $content.RaiseEvent($opening)
    $menu = $cell.ContextMenu
    $menu.PlacementTarget = $cell
    $menu.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.ContextMenu]::OpenedEvent))
    $menu.ClearValue([Windows.Controls.ContextMenu]::PlacementTargetProperty)
    return $menu.Items[0]
}

function Pump-Dispatcher([int]$Milliseconds = 20) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($Milliseconds)
    $timer.Add_Tick({ $timer.Stop(); $frame.Continue = $false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}

function Invoke-WindowHandler([string]$Name, [object[]]$Arguments) {
    [void]$window.GetType().GetMethod($Name, [Reflection.BindingFlags]'Instance,Public,NonPublic').Invoke($window, $Arguments)
}

function Start-TestUpdateCheck {
    # Complete the same asynchronous check as the real button without contacting GitHub.
    $method = $window.GetType().GetMethod('CheckForUpdatesAsync', [Reflection.BindingFlags]'Instance,NonPublic')
    $delegateType = $method.GetParameters()[0].ParameterType
    $resultType = $delegateType.GenericTypeArguments[0].GenericTypeArguments[0]
    $sourceType = [Threading.Tasks.TaskCompletionSource`1].MakeGenericType($resultType)
    $source = $sourceType::new()
    $check = { $source.Task }.GetNewClosure() -as $delegateType
    [void]$method.Invoke($window, @($check, $true))
    return $source
}

function Invoke-Manager([string]$Name, [object[]]$Arguments) {
    [void]$managerType.GetMethod($Name, [Reflection.BindingFlags]'Static,Public,NonPublic').Invoke($null, $Arguments)
}

function Invoke-ComboBoxItemClick([Windows.Controls.ComboBoxItem]$Item) {
    $click = [Windows.Input.MouseButtonEventArgs]::new(
        [Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, [Windows.Input.MouseButton]::Left)
    $click.RoutedEvent = [Windows.UIElement]::MouseLeftButtonUpEvent
    $Item.RaiseEvent($click)
    Pump-Dispatcher
}

function Set-TestDateFormat([string]$Format, [string]$Choice) {
    $state = @{}
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(20)
    $timer.Add_Tick({
        $dialog = $window.OwnedWindows | Where-Object { $_ -is [WatchedFilmsTracker.Source.Views.DateFormatDialog] } | Select-Object -First 1
        if ($null -eq $dialog) { return }
        $timer.Stop()
        $dialog.Opacity = 0
        $state.Question = $dialog.FindName('QuestionText').Text
        $state.Unmatched = $dialog.FindName('UnmatchedText').Text
        $state.Before = $dialog.FindName('OldExampleText').Text
        $state.After = $dialog.FindName('NewExampleText').Text
        if ($Choice -eq 'Close') { $dialog.Close() }
        else { $dialog.FindName($Choice).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) }
    }.GetNewClosure())
    $timer.Start()
    try { $dateFormat.SelectedValue = $Format }
    finally { $timer.Stop() }
    Pump-Dispatcher
    Assert-True ($state.Count -gt 0) "Changing to $Format asks about existing dates."
    return $state
}

function Invoke-TestMouseWheel([Windows.UIElement]$Target, [int]$Delta) {
    $wheel = [Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, $Delta)
    $wheel.RoutedEvent = [Windows.UIElement]::PreviewMouseWheelEvent
    $Target.RaiseEvent($wheel)
    if (-not $wheel.Handled) {
        $wheel.RoutedEvent = [Windows.UIElement]::MouseWheelEvent
        $Target.RaiseEvent($wheel)
    }
    Update-TestLayout
}

function Assert-ClosedComboBoxWheel([Windows.Controls.ComboBox]$Combo) {
    $viewer = [WatchedFilmsTracker.Source.Views.MainWindow]::FindAncestor[Windows.Controls.ScrollViewer]($Combo)
    $selection = $Combo.SelectedIndex
    # Closing a dropdown leaves keyboard focus on the combo box.
    [void]$Combo.Focus()
    $viewer.ScrollToTop()
    Update-TestLayout
    Assert-True ($Combo.IsKeyboardFocusWithin -and -not $Combo.IsDropDownOpen) "$($Combo.Name) has focus with its list closed."
    Invoke-TestMouseWheel $Combo -120
    $offset = $viewer.VerticalOffset
    Assert-True ($Combo.SelectedIndex -eq $selection -and $offset -gt 0) "Wheeling down over $($Combo.Name) scrolls the panel and keeps the selection."
    Invoke-TestMouseWheel $Combo 120
    Assert-True ($Combo.SelectedIndex -eq $selection -and $viewer.VerticalOffset -lt $offset) "Wheeling up over $($Combo.Name) scrolls the panel and keeps the selection."
    Invoke-TestMouseWheel $Combo 120
    Assert-True ($Combo.SelectedIndex -eq $selection) "Wheeling at the top of the panel keeps the $($Combo.Name) selection."
}

function Assert-StatisticsWheel([Windows.UIElement]$Target, [string]$Description, [bool]$HasOverflow) {
    $inner = [WatchedFilmsTracker.Source.Views.MainWindow]::FindAncestor[Windows.Controls.ScrollViewer]($Target)
    $statistics.Content.ScrollToTop()
    Update-TestLayout
    Invoke-TestMouseWheel $Target -120
    $downOffset = $statistics.Content.VerticalOffset
    Assert-True ($inner.VerticalOffset -eq 0) "The $Description stays put while the panel can scroll."
    Invoke-TestMouseWheel $Target 120
    Assert-True ($downOffset -gt 0 -and $statistics.Content.VerticalOffset -lt $downOffset) "Wheeling over the $Description scrolls the statistics panel in both directions."
    if ($HasOverflow) {
        $statistics.Content.ScrollToEnd()
        Update-TestLayout
        Invoke-TestMouseWheel $Target -120
        Assert-True ($inner.VerticalOffset -gt 0) "The $Description can still scroll when the panel reaches its end."
    }
}

function Get-ControlBounds([string]$Name) {
    $control = $window.FindName($Name)
    $origin = $control.TranslatePoint([Windows.Point]::new(0, 0), $window.Content)
    return [Windows.Rect]::new($origin, $control.RenderSize)
}

function Update-TestLayout([int]$Width = 1250) {
    for ($pass = 0; $pass -lt 3; $pass++) {
        Pump-Dispatcher
        $window.Content.Measure([Windows.Size]::new($Width, 900))
        $window.Content.Arrange([Windows.Rect]::new(0, 0, $Width, 900))
        $window.Content.UpdateLayout()
    }
}

$originalLocation = (Get-Location).Path
$originalDirectory = [Environment]::CurrentDirectory
$originalBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
$testRoot = [string](Join-Path ([IO.Path]::GetTempPath()) ('WatchedFilmsTrackerMainWindow-' + [Guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($testRoot)
$csvPath = [string](Join-Path $testRoot 'collection.csv')
$jsonPath = [IO.Path]::ChangeExtension($csvPath, '.metadata.json')
$configPath = [string](Join-Path $testRoot 'settings.conf')
$managerType = $assembly.GetType('WatchedFilmsTracker.Source.Managers.OpenedFilesManager', $true)
$window = $null
try {
    Set-Location -LiteralPath $testRoot
    [Environment]::CurrentDirectory = $testRoot
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $testRoot)
    $window = [WatchedFilmsTracker.Source.Views.MainWindow]::new()
    Pump-Dispatcher
    $programInformationType = $assembly.GetType('WatchedFilmsTracker.Source.ProgramInformation', $true)
    $programNameProperty = $programInformationType.GetProperty('Name', [Reflection.BindingFlags]'Static,Public,NonPublic')
    $programName = $programNameProperty.GetValue($null)
    Assert-True ($window.Title -eq $programName) 'Startup without a collection uses the application name as its window title.'

    $defaultWidth = $window.Width
    Assert-True ($window.MinWidth -le $defaultWidth -and $defaultWidth -lt 1150) 'The default window fits below the former minimum width.'
    $sidebar = $window.FindName('RightSidebar')
    $sidebarTabs = $window.FindName('SidebarTabs')
    $information = $window.FindName('FileInformationTab')
    $settings = $window.FindName('SettingsTab')
    $preferences = $window.FindName('FilePreferencesTab')
    $statistics = $window.FindName('CollectionStatisticsExpander')
    Assert-True ($sidebarTabs -is [Windows.Controls.TabControl] -and
        ($sidebarTabs.Items.Header -join '|') -ceq 'File information|File Preferences|Program Settings' -and
        $information.IsSelected -and $statistics.IsExpanded) 'The three sidebar tabs open on File information with statistics expanded below.'
    $filePanels = @{
        NewFilePanel = @('ButtonNewFile')
        OpenFilePanel = @('buttonOpenFile', 'buttonOpenLocally', 'buttonOpenContainingFolder', 'buttonOpenLocalFolder')
        SaveFilePanel = @('buttonSave', 'buttonSaveAll', 'buttonSaveAs', 'buttonSaveLocally', 'buttonRevertChanges')
    }
    foreach ($name in $filePanels.Keys) {
        $panel = $window.FindName($name)
        $outside = @($filePanels[$name] | Where-Object { -not $panel.IsAncestorOf($window.FindName($_)) })
        Assert-True ($panel -is [Windows.Controls.Border] -and $outside.Count -eq 0) "$name groups its file actions in a separate border."
    }

    $search = $window.FindName('searchTextBox')
    $placeholder = $window.FindName('SearchPlaceholderText')
    $clearSearch = $window.FindName('clearSearchButton')
    Assert-True ($search.Text -eq '' -and $placeholder.Visibility -eq [Windows.Visibility]::Visible -and
        $placeholder.Text -eq 'Search collection data' -and -not $placeholder.IsHitTestVisible) 'Search starts empty with a generic, click-through placeholder.'
    Assert-True ($clearSearch.Visibility -eq [Windows.Visibility]::Hidden) 'The clear-search button is hidden when there is no query.'
    $window.Opacity = 0
    $window.ShowActivated = $false
    $window.ShowInTaskbar = $false
    $window.Show()
    [void]$search.Focus()
    Pump-Dispatcher
    Assert-True ($search.IsKeyboardFocusWithin -and $placeholder.Visibility -eq [Windows.Visibility]::Collapsed -and
        $search.Text -eq '') 'The placeholder disappears on the first focus without becoming search text.'
    $search.Text = 'invoice 2026'
    Pump-Dispatcher
    Assert-True ($clearSearch.Visibility -eq [Windows.Visibility]::Visible -and
        $placeholder.Visibility -eq [Windows.Visibility]::Collapsed) 'Typing a query displays the clear button and keeps the placeholder hidden.'

    # Hit-test both ends of the query because an ancestor can clip the textbox even when its scroll offset is zero.
    $folderButton = $window.FindName('buttonOpenLocalFolder')
    foreach ($width in @(1600, $window.MinWidth, $defaultWidth, 1600)) {
        $window.Width = $width
        Pump-Dispatcher
        $savePanel = Get-ControlBounds 'SaveFilePanel'
        $about = Get-ControlBounds 'buttonAbout'
        $sidebarBounds = Get-ControlBounds 'RightSidebar'
        Assert-True ($about.Left -ge $savePanel.Right -and $about.Top -ge $savePanel.Top -and
            $about.Bottom -le $savePanel.Bottom -and $about.Right -le $sidebarBounds.Left) "About fits between Save and the sidebar at width $width."
        $gridBounds = Get-ControlBounds 'TabControlMainWindow'
        $tabBounds = Get-ControlBounds 'SidebarTabs'
        $statsBounds = Get-ControlBounds 'CollectionStatisticsExpander'
        Assert-True ($gridBounds.Right -le $sidebarBounds.Left -and $tabBounds.Top -eq $savePanel.Top -and
            $tabBounds.Bottom -le $statsBounds.Top -and $statsBounds.Bottom -eq (Get-ControlBounds 'VersionBar').Top -and
            $sidebarBounds.Right -eq $window.Content.ActualWidth) "The right column runs from the quick actions to the footer at width $width."
        $searchPanel = Get-ControlBounds 'SearchPanel'
        $columnsEnd = Get-ControlBounds 'buttoRenameColumn'
        Assert-True ($searchPanel.Top -ge $gridBounds.Bottom -and $searchPanel.Left -gt $columnsEnd.Right -and
            $searchPanel.Top -lt $columnsEnd.Bottom -and [Math]::Abs($searchPanel.Right - $gridBounds.Right) -lt 1 -and
            $searchPanel.Contains((Get-ControlBounds 'clearSearchButton'))) "Search fits beside the edit buttons at the grid's right edge at width $width."
        if ($width -eq $window.MinWidth) {
            Assert-True ($folderButton.Content.Children[1].Visibility -eq 'Collapsed' -and $folderButton.ToolTip -eq 'Open collections folder' -and
                $folderButton.Content.Children[0].ActualWidth -gt 0) 'Compact file actions keep their icons and tooltips.'
        } elseif ($width -eq 1600) {
            Assert-True ($folderButton.Content.Children[1].Visibility -eq 'Visible') 'Widening the window shows the folder label.'
        }
        foreach ($index in @(0, ($search.Text.Length - 1))) {
            $character = $search.GetRectFromCharacterIndex($index)
            $point = [Windows.Point]::new($character.X + 1, $character.Y + $character.Height / 2)
            $hit = $window.InputHitTest($search.TranslatePoint($point, $window))
            Assert-True ($hit -eq $search -or ($null -ne $hit -and $search.IsAncestorOf($hit))) "Search character $index is visible at window width $width."
        }
    }

    foreach ($height in @(480, 700, 950)) {
        $window.Height = $height
        Pump-Dispatcher
        $statsBounds = Get-ControlBounds 'CollectionStatisticsExpander'
        Assert-True ($sidebarTabs.ActualHeight -eq 300 -and $statsBounds.Top -eq (Get-ControlBounds 'SidebarTabs').Bottom + 3 -and
            $statsBounds.Bottom -eq (Get-ControlBounds 'VersionBar').Top) "Tabs stay 300 px tall and statistics fill the remaining space at height $height."
    }
    $statistics.IsExpanded = $false
    Pump-Dispatcher
    Assert-True ($sidebarTabs.ActualHeight -eq 300) 'Collapsing statistics leaves the tab group at 300 px.'
    $statistics.IsExpanded = $true
    $window.Width = $window.MinWidth
    $window.Height = $window.MinHeight
    Pump-Dispatcher
    $footer = Get-ControlBounds 'VersionBar'
    Assert-True ($window.FindName('VersionBar').Background.Color.ToString() -eq '#FFAFAFAF' -and
        $footer.Width -eq $window.Content.ActualWidth -and $footer.Bottom -eq $window.Content.ActualHeight -and
        $footer.Contains((Get-ControlBounds 'LabelVersion')) -and $footer.Contains((Get-ControlBounds 'LabelAuthor')) -and
        $window.FindName('LabelVersion').Content -eq $window.DataContext.ProgramVersion -and
        $window.FindName('LabelAuthor').Content -eq $window.DataContext.ProgramCopyright) 'The full-width grey footer shows the version and author copyright.'
    $gridBounds = Get-ControlBounds 'TabControlMainWindow'
    $searchPanel = Get-ControlBounds 'SearchPanel'
    Assert-True ($searchPanel.Bottom -le $footer.Top) 'Search stays above the footer at the minimum window size.'
    $statsBounds = Get-ControlBounds 'CollectionStatisticsExpander'
    foreach ($tab in $sidebarTabs.Items) {
        if (-not $tab.IsEnabled) { continue }
        $tab.IsSelected = $true
        Pump-Dispatcher
        Assert-True ($tab.Content.IsVisible -and $tab.Content.ViewportHeight -gt 0 -and
            $statistics.Content.ViewportHeight -gt 0 -and $statistics.Content.IsVisible -and
            $statsBounds.Equals((Get-ControlBounds 'CollectionStatisticsExpander')) -and
            $statsBounds.Bottom -eq $footer.Top) "$($tab.Header) and statistics share the minimum-height window without moving the footer."
    }
    Assert-True ($sidebarTabs.ActualHeight -lt 300 -and $statsBounds.Height -ge 72) 'Short windows keep both sidebar sections accessible.'
    $information.IsSelected = $true
    foreach ($name in @('buttonAddRecord', 'buttonDeleteFilmRecord', 'buttonSelectLast', 'buttonClearAll',
        'buttonAddColumn', 'buttoRemoveColumn', 'buttoRenameColumn')) {
        $bounds = Get-ControlBounds $name
        Assert-True ($bounds.Width -gt 0 -and $bounds.Top -ge $gridBounds.Bottom -and
            $bounds.Right -le $searchPanel.Left -and $bounds.Bottom -le $footer.Top) "$name fits below the grid at the minimum window size."
    }
    $window.Width = $defaultWidth
    $window.Height = [WatchedFilmsTracker.Source.Managers.SettingsManager]::WindowHeight

    [void]$window.FindName('ButtonNewFile').Focus()
    Pump-Dispatcher
    Assert-True ($search.Text -eq 'invoice 2026' -and $placeholder.Visibility -eq [Windows.Visibility]::Collapsed) 'Leaving search preserves the real query.'
    Invoke-WindowHandler 'searchClearButton_ClearText' @($clearSearch, [Windows.RoutedEventArgs]::new())
    Pump-Dispatcher
    Assert-True ($search.Text -eq '' -and $search.IsKeyboardFocusWithin -and
        $clearSearch.Visibility -eq [Windows.Visibility]::Hidden -and
        $placeholder.Visibility -eq [Windows.Visibility]::Collapsed) 'Clearing search leaves an empty, focused textbox ready for another query.'
    [void]$window.FindName('ButtonNewFile').Focus()
    Pump-Dispatcher
    Assert-True ($placeholder.Visibility -eq [Windows.Visibility]::Visible -and $search.Text -eq '') 'The generic placeholder returns after an empty search loses focus.'
    $window.Hide()

    $updatesPanel = $window.FindName('ProgramUpdatesPanel')
    $updateButton = $window.FindName('CheckUpdatesButton')
    $progress = $window.FindName('UpdateProgress')
    $choices = $window.FindName('AvailableUpdates')
    $notification = $window.FindName('TextBlockNewVersion')
    $installed = $window.FindName('InstalledVersionText').Text
    Assert-True ($installed -eq "Installed $($window.DataContext.InstalledVersion)" -and
        $window.FindName('UpdateResults').Visibility -eq 'Collapsed') 'The installed version is visible before the first update check.'
    $pending = Start-TestUpdateCheck
    Assert-True ($settings.IsSelected -and $updatesPanel.Header -eq 'Program updates' -and $progress.Visibility -eq 'Visible' -and
        $progress.IsIndeterminate -and -not $updateButton.IsEnabled -and
        $window.FindName('SettingsUpdateBlock').Text -eq 'Checking for updates…') 'Checking keeps the heading, shows progress and blocks repeated checks.'

    $updateType = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.AvailableUpdate', $true)
    $channelType = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.UpdateChannel', $true)
    $constructor = $updateType.GetConstructors()[0]
    $offers = [Array]::CreateInstance($updateType, 2)
    $offers[0] = $constructor.Invoke(@($channelType::Stable, '0.15', $null, [uri]'https://github.com/OskarKamil/WatchedFilmsWPF/releases/tag/0.15'))
    $offers[1] = $constructor.Invoke(@($channelType::Beta, '0.16', 2, [uri]'https://github.com/OskarKamil/WatchedFilmsWPF/releases/tag/0.16-beta.2'))
    $pending.SetResult($offers)
    Pump-Dispatcher
    $information.IsSelected = $true
    Pump-Dispatcher
    Invoke-WindowHandler 'ShowProgramUpdates' @($window, [Windows.RoutedEventArgs]::new())
    Update-TestLayout $window.MinWidth
    Assert-True ($settings.IsSelected -and $notification.Visibility -eq 'Visible' -and
        $settings.Content.VerticalOffset -eq $settings.Content.ScrollableHeight -and
        $choices.Items.Count -eq 2 -and $updateButton.IsEnabled -and $updateButton.Content -eq 'Check for updates' -and
        $progress.Visibility -eq 'Collapsed') 'The notification opens both options in Settings and the check button remains reusable.'
    foreach ($index in 0, 1) {
        $container = $choices.ItemContainerGenerator.ContainerFromIndex($index)
        $link = $choices.ItemTemplate.FindName('ReleaseLink', $container)
        $hint = $choices.ItemTemplate.FindName('ReleaseHint', $container)
        Assert-True ($link.NavigateUri -eq $offers[$index].Page -and ($hint.Text.Contains('Recommended') -eq ($index -eq 0))) "Release $index links to its own page and only stable is recommended."
    }
    $pending = Start-TestUpdateCheck
    Assert-True ($choices.Items.Count -eq 0 -and $notification.Visibility -eq 'Collapsed' -and
        $window.FindName('InstalledVersionText').Text -eq $installed) 'A recheck clears stale links and preserves the installed version.'
    $pending.SetException([IO.IOException]::new('Offline'))
    Pump-Dispatcher
    Assert-True ($updateButton.IsEnabled -and $progress.Visibility -eq 'Collapsed' -and
        $window.FindName('SettingsUpdateBlock').Text.Contains('try again')) 'A failed check offers a retry and clears the progress indicator.'
    $pending = Start-TestUpdateCheck
    $pending.SetResult([Array]::CreateInstance($updateType, 0))
    Pump-Dispatcher
    Assert-True ($updateButton.IsEnabled -and $progress.Visibility -eq 'Collapsed' -and
        $window.FindName('SettingsUpdateBlock').Text -eq 'No updates found.') 'An empty result leaves a visible status and an enabled check button.'

    foreach ($name in @('buttonAddRecord', 'buttonDeleteFilmRecord', 'buttonClearAll', 'buttonAddColumn',
        'buttoRemoveColumn', 'buttoRenameColumn', 'buttonSave', 'buttonSaveAs', 'buttonRevertChanges')) {
        Assert-True (-not $window.FindName($name).IsEnabled) "No-file startup disables $name."
    }
    foreach ($name in @('ButtonAddColumn_Click', 'ButtonAddRecord_Click', 'ButtonDeleteRecord_Click',
        'RemoveColumnButton_Click', 'RenameColumnButton_Click', 'ClearAll')) {
        Invoke-WindowHandler $name @($window, [Windows.RoutedEventArgs]::new())
    }
    Assert-True $true 'No-file row and column action handlers safely ignore an invocation.'
    Assert-True (-not $window.FindName('FileInformationBody').IsEnabled) 'No-file startup disables collection information controls.'
    Assert-True (-not $preferences.IsEnabled -and $null -eq $window.FindName('TableStructureTab')) 'No-file startup disables File Preferences and there is no separate structure tab.'
    $configuration = $assembly.GetCustomAttributes([Reflection.AssemblyConfigurationAttribute], $false)[0].Configuration
    $expectedVisibility = if ($configuration -eq 'Debug') { [Windows.Visibility]::Visible } else { [Windows.Visibility]::Collapsed }
    Assert-True ($window.FindName('DebugButtonsPanel').Visibility -eq $expectedVisibility) "Table structure debug buttons are $expectedVisibility in $configuration builds."
    $simulations = $window.FindName('UpdateSimulationPanel')
    Assert-True ($simulations.Visibility -eq $expectedVisibility) "Update simulations are $expectedVisibility in $configuration builds."
    if ($configuration -eq 'Debug') {
        $version = [version]($window.DataContext.InstalledVersion.Split('-')[0])
        $next = "$($version.Major).$($version.Minor + 1)"
        $following = "$($version.Major).$($version.Minor + 2)"
        $nextBeta = "$next Beta 1"
        if ($window.DataContext.InstalledVersion -match '^([0-9.]+)-beta[.-]?(\d*)$') {
            $nextBeta = "$($Matches[1]) Beta $([int]$Matches[2] + 1)"
        }
        $scenarios = [ordered]@{
            SimulateStableButton = "$next Stable"
            SimulateBetaButton = $nextBeta
            SimulateBothButton = "$next Stable, $following Beta 1"
        }
        foreach ($scenario in $scenarios.Keys) {
            $button = $window.FindName($scenario)
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Assert-True (-not $simulations.IsEnabled -and -not $updateButton.IsEnabled -and
                $progress.Visibility -eq 'Visible' -and $choices.Items.Count -eq 0) "$scenario runs through the normal checking state."
            $timer = [Diagnostics.Stopwatch]::StartNew()
            while (-not $updateButton.IsEnabled -and $timer.Elapsed.TotalSeconds -lt 5) { Pump-Dispatcher }
            Update-TestLayout $window.MinWidth
            $names = ($choices.Items | ForEach-Object DisplayName) -join ', '
            Assert-True ($names -ceq $scenarios[$scenario] -and $simulations.IsEnabled -and
                $window.FindName('SettingsUpdateBlock').Text.StartsWith('Simulation') -and
                $window.FindName('UpdateNotification').Text.StartsWith('Simulation')) "$scenario displays the expected simulated release choices."
            for ($index = 0; $index -lt $choices.Items.Count; $index++) {
                $container = $choices.ItemContainerGenerator.ContainerFromIndex($index)
                $link = $choices.ItemTemplate.FindName('ReleaseLink', $container)
                Assert-True (-not $link.IsEnabled -and $null -eq $link.NavigateUri) 'Simulated releases have no active download links.'
            }
        }
    }
    $saveAll = $window.FindName('buttonSaveAll')
    $saveAllIcon = $saveAll.Content.Children[0]
    Assert-True (-not $saveAll.IsEnabled -and $saveAllIcon.Opacity -eq 0.5) 'Save All starts disabled with a dimmed icon.'
    Assert-True ($window.FindName('JsonForNewFilesAskRadioButton').IsChecked -eq $true) 'New-file JSON preference defaults to Ask each time.'

    $information.IsSelected = $true
    $films = [WatchedFilmsTracker.Source.Models.CommonCollections]::GetCommonCollectionByName('Films')
    Invoke-Manager 'CreateEmptyCollectionFile' @($films)
    # An unshown window does not generate tab containers; select the logical item explicitly.
    $tabs = $managerType.GetProperty('TabsOfOpenedFiles', [Reflection.BindingFlags]'Static,Public,NonPublic').GetValue($null)
    $tabControl = $window.FindName('TabControlMainWindow')
    $tabControl.SelectedItem = $tabs[$tabs.Count - 1]
    Pump-Dispatcher
    Assert-True ($window.Title.Contains($programName) -and $window.Title.Contains('New File')) 'Creating a collection updates the title while retaining the application name.'
    Assert-True ($window.FindName('buttonAddRecord').IsEnabled -and $window.FindName('buttonAddColumn').IsEnabled) 'An open empty collection enables adding rows and columns.'
    Assert-SelectionActions $false 'Selection actions remain disabled until cells are selected.'
    $collectionType = $window.FindName('CollectionTypeComboBox')
    Assert-True (-not $preferences.IsEnabled -and $null -eq $collectionType.SelectedItem) 'CSV-only collections have no active File Preferences.'
    $templateNames = $window.FindName('ButtonNewFile').ContextMenu.Items.Header
    Assert-True ($templateNames -ccontains 'TV series' -and $templateNames -notcontains 'Series') 'The New file menu lists TV series under its display name.'

    $delimiter = $window.FindName('DelimiterComboBox')
    Assert-True ($delimiter -is [Windows.Controls.ComboBox] -and $delimiter.Items.Count -ge 4) 'File information provides a delimiter dropdown.'
    $jsonCheckBox = $window.FindName('UseJsonCompanionCheckBox')
    $jsonPathBox = $window.FindName('TextBoxCompanionPath')
    Assert-True ($jsonCheckBox -is [Windows.Controls.CheckBox]) 'The JSON companion checkbox is in file information.'
    Assert-True ($jsonPathBox -is [Windows.Controls.TextBox] -and $jsonPathBox.IsReadOnly -and $jsonPathBox.Focusable) 'The companion path is selectable and read-only.'
    $newFile = $window.CurrentWorkingFile()
    $jsonCheckBox.SetCurrentValue([Windows.Controls.CheckBox]::IsCheckedProperty, $true)
    Invoke-WindowHandler 'UseJsonCompanionCheckBox_Click' @($jsonCheckBox, [Windows.RoutedEventArgs]::new())
    Pump-Dispatcher
    Assert-True ($newFile.Filepath -eq '' -and $newFile.Metadata.StoreInJson -and $newFile.HasUnsavedChanges) 'Enabling JSON on an unsaved collection remembers the choice without requesting a path.'
    Assert-True ($saveAll.IsEnabled -and $saveAllIcon.Opacity -eq 1.0) 'Save All enables and restores its icon for pending changes.'
    [void]$newFile.RevertChanges()
    Pump-Dispatcher

    $preferences.IsSelected = $true
    $panel = $window.FindName('CollectionStatisticsPanel')
    $panel.FindName('StatisticsEditorExpander').IsExpanded = $true
    Update-TestLayout
    Assert-True ($preferences.IsEnabled -and $preferences.Content.IsAncestorOf($collectionType) -and
        $collectionType.SelectedItem -eq $films -and $collectionType.Text -eq 'Films') 'File Preferences shows the active collection type when JSON is enabled.'
    $dateColumn = $window.FindName('DateColumnComboBox')
    $dateFormat = $window.FindName('DateFormatComboBox')
    $today = $window.FindName('defaultDateBox')
    Assert-True ($preferences.Content.IsAncestorOf($today) -and $today.IsChecked -and
        $dateColumn.Text -eq 'Finish Date' -and $dateColumn.Items.Label -notcontains '#' -and
        $dateFormat.SelectedValue -ceq 'dd/MM/yyyy' -and $dateFormat.Text.Contains('23/04/2026')) 'The template selects Finish Date and shows a format example without offering generated row numbers.'
    $today.IsChecked = $false
    $today.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.CheckBox]::ClickEvent))
    $dateColumn.SelectedIndex = 2
    $records = $newFile.CollectionOfRecords
    $grid = $newFile.DataGrid
    $records.AddRecordFromText("  Café & C++ #1  `t  `tFilm`t2026", "`t")
    Update-TestLayout
    Select-FirstCell $newFile 4
    $item = Get-CellSearchItem $grid 4
    Assert-True ($item.Header -eq 'Search Google' -and $item.IsEnabled -and
        $item.CommandParameter -ceq 'https://www.google.com/search?q=2026') 'One selected cell offers a Google search for just its value.'
    Select-FirstCell $newFile 1
    $item = Get-CellSearchItem $grid 1
    $title = 'Caf%C3%A9%20%26%20C%2B%2B%20%231'
    Assert-True ($grid.SelectedCells.Count -eq 2 -and $item.CommandParameter -ceq "https://www.google.com/search?q=${title}%202026") 'Right-clicking either selected cell preserves the selection and combines the encoded title and year.'
    Select-FirstCell $newFile 0
    Select-FirstCell $newFile 2
    $grid.Columns[4].DisplayIndex = 1
    $item = Get-CellSearchItem $grid 4
    Assert-True ($item.CommandParameter -ceq "https://www.google.com/search?q=2026%20$title") 'Search follows displayed columns and skips generated numbers and whitespace.'
    $grid.Columns[4].DisplayIndex = 4
    $item = Get-CellSearchItem $grid 5
    Assert-True ($grid.SelectedCells.Count -eq 1 -and $grid.SelectedCells[0].Column -eq $grid.Columns[5] -and
        -not $item.IsEnabled -and $null -eq $item.CommandParameter) 'Right-clicking a blank cell outside the selection cannot reuse the previous query.'
    $grid.CurrentCell = $grid.SelectedCells[0]
    [void]$grid.BeginEdit()
    $editor = $grid.Columns[5].GetCellContent($grid.Items[0])
    Assert-True ($editor -is [Windows.Controls.TextBox] -and $null -eq $editor.Parent.ContextMenu) 'Editing a cell keeps its normal text menu.'
    [void]$grid.CancelEdit()
    $records.DeleteAllRecords()

    $records.AddRecordFromText("A`t02/03/2025`t02/03/2025`t`t`t29/02/2024", "`t")
    $records.AddRecordFromText("B`t03/02/2025`t`t`t`t31/02/2025", "`t")
    $grid.Items.SortDescriptions.Add([ComponentModel.SortDescription]::new($grid.Columns[2].SortMemberPath, 'Ascending'))
    Assert-True ($grid.Items[0].Cells[1].Value -eq 'B' -and $grid.Items[0].Cells[2].CellDataType -eq 'Date' -and
        $dateFormat.IsEnabled -and $newFile.HasUnsavedChanges) 'Selecting a column sets its type to Date and enables chronological sorting with autofill off.'
    Update-TestLayout
    Select-FirstCell $newFile 1
    $grid.SelectedCells.Add([Windows.Controls.DataGridCellInfo]::new($grid.Items[0], $grid.Columns[1]))
    $item = Get-CellSearchItem $grid 1
    Assert-True ($item.CommandParameter -ceq 'https://www.google.com/search?q=B%20A') 'Google search follows the visible sort order across rows.'
    $grid.SelectedCells.Clear()
    $rows = $newFile.GetObservableCollectionOfRecords()
    $preview = Set-TestDateFormat 'MM/dd/yyyy' 'Close'
    Assert-True ($preview.Question.Contains('3 existing dates') -and $preview.Unmatched.Contains('1 value') -and
        $preview.Before -eq '23/04/2026' -and $preview.After -eq '04/23/2026') 'The prompt previews both formats, convertible dates and unmatched values.'
    Assert-True ($dateFormat.SelectedValue -ceq 'dd/MM/yyyy' -and $newFile.Metadata.DateSettings.Format -ceq 'dd/MM/yyyy' -and
        $rows[0].Cells[2].Value -eq '02/03/2025' -and $grid.Items[0].Cells[1].Value -eq 'B') 'Closing the prompt restores the selection and leaves dates and sorting unchanged.'
    $search.Text = '29/02/2024'
    Assert-True ($grid.Items.Count -eq 1) 'The search hides one record before conversion.'
    $changes = @{ Count = 0 }
    $countChanges = [EventHandler]{ $changes.Count++ }
    $newFile.add_ContentChanged($countChanges)
    $null = Set-TestDateFormat 'MM/dd/yyyy' 'ConvertButton'
    $newFile.remove_ContentChanged($countChanges)
    Assert-True ($changes.Count -eq 1 -and $grid.Items.Count -eq 0 -and
        $rows[0].Cells[2].Value -eq '03/02/2025' -and $rows[1].Cells[2].Value -eq '02/03/2025' -and
        $rows[0].Cells[6].Value -eq '02/29/2024') 'One change converts all Date columns, including hidden rows, and refreshes the filter.'
    Assert-True ($rows[1].Cells[6].Value -eq '31/02/2025' -and $rows[0].Cells[3].Value -eq '02/03/2025') 'Invalid dates and date-like text in String columns stay untouched.'
    $search.Text = ''
    Assert-True ($grid.Items[0].Cells[1].Value -eq 'B' -and
        $rows[0].Cells[2].ComparableValue -eq [DateTime]::new(2025,3,2)) 'Conversion preserves calendar dates and chronological order when swapping month and day.'
    $null = Set-TestDateFormat 'dd/MM/yyyy' 'FormatOnlyButton'
    Assert-True ($grid.Items[0].Cells[1].Value -eq 'A' -and $grid.Items[0].Cells[2].Value -eq '03/02/2025' -and
        -not $newFile.Metadata.DateSettings.DefaultDateIsToday) 'Changing only the format refreshes a live sort without rewriting values or enabling autofill.'
    $newFile.GetDataGridManager().RenameColumnAt(2, 'Finished')
    Assert-True ($dateColumn.Text -eq 'Finished') 'Renaming the chosen column updates the dropdown.'
    $records.DeleteColumnAt(2)
    Assert-True ($dateColumn.SelectedIndex -eq 0 -and -not $today.IsEnabled -and
        $dateColumn.Items.Label -notcontains 'Finished') 'Deleting the chosen column clears the target and disables autofill.'
    [void]$newFile.RevertChanges()
    Update-TestLayout
    Assert-True ($today.IsChecked -and $dateColumn.Text -eq 'Finish Date' -and $dateFormat.SelectedValue -ceq 'dd/MM/yyyy' -and
        -not $newFile.HasUnsavedChanges) 'Reverting a new collection restores template preferences without dirtying it.'
    $applyChanges = $window.FindName('ApplyChangesButton')
    Assert-True ($applyChanges.ActualHeight -gt 0 -and $applyChanges.IsEnabled) "Apply changes is visible and enabled with an open collection in $configuration builds."
    $columnItems = $window.FindName('ItemsColumnsDataTypes')
    $generatedTypes = $columnItems.ItemTemplate.FindName('ColumnTypeChoices', $columnItems.ItemContainerGenerator.ContainerFromIndex(0))
    $dataTypes = $columnItems.ItemTemplate.FindName('ColumnTypeChoices', $columnItems.ItemContainerGenerator.ContainerFromIndex(1))
    Assert-True ($null -ne $generatedTypes -and -not $generatedTypes.IsEnabled -and $dataTypes.IsEnabled) 'Only the generated column has disabled type choices.'

    $resultItems = $panel.FindName('StatisticResultsItems')
    foreach ($rowCount in 1, 50) {
        $table = [Data.DataTable]::new()
        [void]$table.Columns.Add('Total', [int])
        foreach ($value in 1..$rowCount) { [void]$table.Rows.Add($value) }
        $panel.DataContext.Results.Add([WatchedFilmsTracker.Source.Statistics.StatisticReportResult]::new(
            'Sample totals', $table.DefaultView))
        Update-TestLayout
        $presenter = $resultItems.ItemContainerGenerator.ContainerFromIndex(0)
        $grid = $resultItems.ItemTemplate.FindName('ResultGrid', $presenter)
        $cell = $grid.Columns[0].GetCellContent($grid.Items[0])
        Assert-StatisticsWheel $cell "$rowCount-row result grid" ($rowCount -eq 50)
        $panel.DataContext.Results.Clear()
    }

    $editorList = $panel.FindName('ExistingStatisticsList')
    foreach ($count in 1, 25) {
        foreach ($index in 1..$count) {
            $definition = [WatchedFilmsTracker.Source.Statistics.StatisticDefinition]::new()
            $definition.Name = "Statistic $index"
            $panel.DataContext.Definitions.Add($definition)
        }
        Update-TestLayout
        $item = $editorList.ItemContainerGenerator.ContainerFromIndex(0)
        Assert-StatisticsWheel $item "$count-item Modify statistics list" ($count -eq 25)
        $panel.DataContext.Definitions.Clear()
    }
    $statistics.Content.ScrollToEnd()
    Update-TestLayout
    $statisticsOffset = $statistics.Content.VerticalOffset
    $information.IsSelected = $true
    Update-TestLayout
    Assert-True ($statisticsOffset -gt 0 -and $statistics.Content.VerticalOffset -eq $statisticsOffset -and
        $information.Content.VerticalOffset -eq 0 -and $window.CurrentWorkingFile() -eq $newFile) 'Switching sidebar tabs preserves the statistics scroll position and active collection.'

    # Lay out the popup offscreen so clicks reach the actual WPF item containers.
    $preferences.IsSelected = $true
    Update-TestLayout
    $popup = $collectionType.Template.FindName('PART_Popup', $collectionType).Child
    $popup.Measure([Windows.Size]::new($collectionType.ActualWidth, 400))
    $popup.Arrange([Windows.Rect]::new(0, 0, $collectionType.ActualWidth, 400))
    $popup.UpdateLayout()
    $filmsItem = $collectionType.ItemContainerGenerator.ContainerFromItem($films)
    $comicsItem = $collectionType.ItemContainerGenerator.ContainerFromItem(
        [WatchedFilmsTracker.Source.Models.CommonCollections]::Resolve('Comics'))
    Invoke-ComboBoxItemClick $filmsItem
    Assert-True ($filmsItem.IsSelected -and -not $newFile.HasUnsavedChanges) 'Reselecting the current type keeps it selected and the file clean.'
    Invoke-ComboBoxItemClick $comicsItem
    Assert-True ($comicsItem.IsSelected -and -not $filmsItem.IsSelected -and $newFile.Metadata.CollectionType -eq 'Comics' -and
        $newFile.HasUnsavedChanges) 'Changing the type moves the selection and updates the file metadata.'
    Invoke-ComboBoxItemClick $comicsItem
    Assert-True ($comicsItem.IsSelected -and $collectionType.Text -eq 'Comics') 'Clicking the same type again keeps the selected item highlighted.'
    $seriesItem = $collectionType.ItemContainerGenerator.ContainerFromItem(
        [WatchedFilmsTracker.Source.Models.CommonCollections]::Resolve('Series'))
    Invoke-ComboBoxItemClick $seriesItem
    Assert-True ($collectionType.Text -ceq 'TV series' -and $newFile.Metadata.CollectionType -ceq 'Series') 'TV series keeps the existing collection identifier in metadata.'
    $information.IsSelected = $true
    $delimiter.SelectedValue = ';'
    Assert-True ($newFile.Delimiter -eq ';' -and $delimiter.Text -eq 'Semicolon (;)') 'The semicolon option updates the active collection.'
    $pathBoxes = @($window.FindName('TextBoxFilePath'), $jsonPathBox)
    $longPath = 'C:\A folder with spaces\' + ('verylongpathsegment' * 20) + '\My films.csv'
    foreach ($box in $pathBoxes) { $box.SetCurrentValue([Windows.Controls.TextBox]::TextProperty, $longPath) }
    foreach ($width in @($window.MinWidth, 1600)) {
        Update-TestLayout $width
        Assert-True ([Math]::Abs($sidebar.ActualWidth - 340) -lt 0.1) "The sidebar stays 340 px wide in a $width px window."
        Assert-True ($information.Content.ExtentWidth -le $information.Content.ViewportWidth + 1 -and
            $statistics.Content.ExtentWidth -le $statistics.Content.ViewportWidth + 1) 'Long content fits within both sidebar sections.'
        foreach ($combo in @($delimiter, $collectionType)) {
            $availableWidth = $combo.ActualWidth
            $combo.Measure([Windows.Size]::new([double]::PositiveInfinity, [double]::PositiveInfinity))
            Assert-True ($availableWidth -ge $combo.DesiredSize.Width) "The full $($combo.Text) selection fits at window width $width."
        }
        foreach ($box in $pathBoxes) {
            Assert-True ($box.LineCount -gt 2 -and $box.ActualWidth -le $information.Content.ViewportWidth) 'Long paths wrap within the available sidebar width.'
            Assert-True ($box.Parent.ActualWidth - $box.ActualWidth -lt 20) 'Path textboxes fill their bordered container.'
        }
    }
    Assert-True ($information.Content.IsAncestorOf($delimiter) -and $information.Content.IsAncestorOf($jsonCheckBox)) 'File information retains the delimiter and JSON switch.'
    $window.Show()
    Pump-Dispatcher
    Assert-ClosedComboBoxWheel $delimiter
    $preferences.IsSelected = $true
    Update-TestLayout
    foreach ($combo in @($collectionType, $dateFormat, $dateColumn)) {
        Assert-ClosedComboBoxWheel $combo
    }
    $information.IsSelected = $true
    $window.Hide()
    [void]$newFile.RevertChanges()
    $jsonPathBox.GetBindingExpression([Windows.Controls.TextBox]::TextProperty).UpdateTarget()
    Invoke-WindowHandler 'UpdateFileInformation' @()

    [IO.File]::WriteAllText($csvPath, "#`tRelease Year`r`nExample`t2020`r`nAnother`t1998`r`n")
    [IO.File]::WriteAllText($jsonPath, '{"collectionType":"Podcasts","statisticsSettings":{"loadOnOpen":false}}')
    Invoke-Manager 'CreateNewCollectionFile' @($csvPath)
    $tabControl.SelectedItem = $tabs[$tabs.Count - 1]
    Pump-Dispatcher
    Assert-True ($collectionType.Text -eq 'Podcasts' -and $collectionType.SelectedItem.Name -eq 'Podcasts') 'Unknown collection types are selected by their stored name.'
    Assert-True ($dateColumn.Items.Label -contains '#' -and $dateColumn.SelectedIndex -eq 0 -and
        -not $today.IsChecked) 'A custom collection can target a real CSV field named # and starts without an inferred target.'
    Assert-True ($jsonPathBox.Text -eq $jsonPath) 'File information shows the exact copyable companion path.'
    Assert-True ($jsonPathBox.Parent -is [Windows.Controls.GroupBox] -and $jsonPathBox.BorderThickness.Left -gt 0) 'The JSON path uses the same bordered read-only textbox style as the file path.'
    $currentFile = $window.CurrentWorkingFile()
    Update-TestLayout
    $item = Get-CellSearchItem $currentFile.DataGrid 1
    Assert-True ($item.CommandParameter -ceq 'https://www.google.com/search?q=Example' -and
        -not $currentFile.HasUnsavedChanges) 'The search uses the clicked CSV field named # and leaves the file clean.'
    $currentFile.DataGrid.SelectedCells.Clear()
    $save = $window.FindName('buttonSave')
    $revert = $window.FindName('buttonRevertChanges')
    $newFile.CollectionOfRecords.AddRecordFromText('1', "`t")
    Select-FirstCell $newFile
    Pump-Dispatcher
    Assert-SelectionActions $false 'Selecting a cell in a background collection leaves the active selection actions disabled.'
    Assert-True ($saveAll.IsEnabled -and $saveAllIcon.Opacity -eq 1.0) 'Changes in a background collection enable Save All and its icon.'
    Assert-True (-not $save.IsEnabled -and -not $revert.IsEnabled) 'Save and Revert stay disabled for the clean active collection.'

    $tabControl.SelectedItem = $tabs[0]
    Pump-Dispatcher
    Assert-True ($collectionType.SelectedItem -eq $films -and $collectionType.Items.Name -notcontains 'Podcasts' -and
        $today.IsChecked -and $dateColumn.Text -eq 'Finish Date') 'Switching tabs restores the type and date settings of the selected file.'
    Assert-SelectionActions $true 'Switching to a selected row number enables row deletion and protects the column.' $false
    Assert-True ($save.IsEnabled -and $revert.IsEnabled) 'Switching to the dirty collection enables Save and Revert.'
    $newFile.DataGrid.SelectedCells.Clear()
    Pump-Dispatcher
    Assert-SelectionActions $false 'Clearing the active collection selection disables its selection actions.'

    $tabControl.SelectedItem = $tabs[1]
    Select-FirstCell $currentFile
    Pump-Dispatcher
    Assert-SelectionActions $true 'Selecting a row number enables row deletion and disables column removal and renaming.' $false
    Invoke-WindowHandler 'RemoveColumnButton_Click' @($window, [Windows.RoutedEventArgs]::new())
    Invoke-WindowHandler 'RenameColumnButton_Click' @($window, [Windows.RoutedEventArgs]::new())
    Assert-True (-not $currentFile.HasUnsavedChanges -and $currentFile.DataGrid.Columns.Count -eq 3) 'Invoking column actions directly on a row number leaves the file clean and intact.'
    $currentFile.DataGrid.SelectedCells.Clear()
    Select-FirstCell $currentFile 1
    Pump-Dispatcher
    Assert-SelectionActions $true 'Selecting the CSV column also named # enables row and column actions.'
    Select-FirstCell $currentFile
    Pump-Dispatcher
    Assert-SelectionActions $true 'A mixed selection that includes a row number protects the column.' $false
    $currentFile.DataGrid.SelectedCells.Clear()
    Select-FirstCell $currentFile 1
    Select-FirstCell $newFile
    $newFile.DataGrid.SelectedCells.Clear()
    Pump-Dispatcher
    Assert-SelectionActions $true 'Clearing a background selection leaves the active selection actions enabled.'
    $currentFile.DataGrid.SelectedCells.Clear()
    Pump-Dispatcher
    Assert-SelectionActions $false 'Clearing the active selection disables its selection actions.'

    $grid = $currentFile.DataGrid
    $records = $currentFile.GetObservableCollectionOfRecords()
    $search.Text = '  xAMp  '
    Assert-True ($grid.Items.Count -eq 1 -and $grid.Items[0] -eq $records[0]) 'Typing filters rows by a trimmed, case-insensitive substring.'
    $search.Text = '1998'
    Assert-True ($grid.Items.Count -eq 1 -and $grid.Items[0] -eq $records[1]) 'Changing the query searches other columns and previously hidden rows.'
    Assert-True ([object]::ReferenceEquals($grid.ItemsSource, $records) -and $currentFile.CreateStatisticsSnapshot().Rows.Count -eq 2 -and
        -not $currentFile.HasUnsavedChanges) 'Searching keeps the full data source intact and the file clean.'

    $tabControl.SelectedItem = $tabs[0]
    Pump-Dispatcher
    Assert-True ($newFile.DataGrid.Items.Count -eq 0) 'The current query also filters the newly selected tab, including no matches.'
    $newFile.GetObservableCollectionOfRecords()[0].Cells[1].Value = '1998'
    Pump-Dispatcher
    Assert-True ($newFile.DataGrid.Items.Count -eq 1) 'An edited cell can bring a row into the current search results.'
    Invoke-WindowHandler 'ButtonAddRecord_Click' @($window, [Windows.RoutedEventArgs]::new())
    Pump-Dispatcher
    Assert-True ($search.Text -eq '' -and $newFile.DataGrid.Items.Count -eq 2 -and
        $newFile.DataGrid.CurrentCell.Item -eq $newFile.DataGrid.Items[1]) 'Adding a record clears the filter and selects the new blank row.'
    $search.Text = '1998'
    Assert-True ($newFile.DataGrid.Items.Count -eq 1) 'Search works immediately after adding a row.'
    $search.Text = '   '
    $tabControl.SelectedItem = $tabs[1]
    Pump-Dispatcher
    Assert-True ($grid.Items.Count -eq 2) 'A whitespace-only query removes the previous filter when returning to a tab.'
    $search.Text = 'missing'
    Assert-True ($grid.Items.Count -eq 0) 'A query without matches hides all rows.'
    Invoke-WindowHandler 'searchClearButton_ClearText' @($clearSearch, [Windows.RoutedEventArgs]::new())
    Assert-True ($grid.Items.Count -eq 2) 'Clearing search restores all rows.'

    [void]$newFile.RevertChanges()
    Pump-Dispatcher
    Assert-True (-not $saveAll.IsEnabled -and $saveAllIcon.Opacity -eq 0.5) 'Clearing background changes disables Save All and dims its icon.'
    $newFile.Delimiter = ','
    Pump-Dispatcher
    Assert-True $saveAll.IsEnabled 'A background metadata change re-enables Save All.'

    # Exercise the close operation after a discard decision without displaying a modal dialog.
    Invoke-Manager 'CloseTab' @($newFile)
    Pump-Dispatcher
    Assert-True ($tabs.Count -eq 1 -and -not $saveAll.IsEnabled -and $saveAllIcon.Opacity -eq 0.5) 'Discarding the only dirty collection disables Save All and dims its icon.'

    $preferences.IsSelected = $true
    $currentFile.SetCompanionStorage($false, $true)
    Assert-True (-not $preferences.IsEnabled -and $information.IsSelected) 'Losing JSON while viewing File Preferences returns to File information.'
    $csvBefore = [Convert]::ToBase64String([IO.File]::ReadAllBytes($csvPath))
    $jsonCheckBox.SetCurrentValue([Windows.Controls.CheckBox]::IsCheckedProperty, $true)
    Invoke-WindowHandler 'UseJsonCompanionCheckBox_Click' @($jsonCheckBox, [Windows.RoutedEventArgs]::new())
    Pump-Dispatcher
    Assert-True ([IO.File]::Exists($jsonPath) -and $currentFile.Metadata.StoreInJson) 'Ticking the JSON checkbox creates its companion immediately.'
    Assert-True ([Convert]::ToBase64String([IO.File]::ReadAllBytes($csvPath)) -eq $csvBefore) 'The checkbox creates metadata without rewriting record data.'
    # With no companion present, disabling needs no delete prompt.
    [IO.File]::Delete($jsonPath)
    $jsonCheckBox.SetCurrentValue([Windows.Controls.CheckBox]::IsCheckedProperty, $false)
    Invoke-WindowHandler 'UseJsonCompanionCheckBox_Click' @($jsonCheckBox, [Windows.RoutedEventArgs]::new())
    Pump-Dispatcher
    Assert-True (-not $currentFile.Metadata.StoreInJson -and $jsonCheckBox.IsChecked -eq $false) 'The checkbox and persistence state remain synchronized after disabling.'

    $yesRadio = $window.FindName('JsonForNewFilesYesRadioButton')
    $yesRadio.IsChecked = $true
    Invoke-WindowHandler 'JsonForNewFilesPreference_Click' @($yesRadio, [Windows.RoutedEventArgs]::new())
    Assert-True ([WatchedFilmsTracker.Source.Managers.SettingsManager]::JsonForNewFiles.ToString() -eq 'Yes') 'The Yes radio updates the new-file JSON preference.'

    $currentFile.SetCompanionStorage($true)
    $preferences.IsSelected = $true
    $statistics.IsExpanded = $false
    Pump-Dispatcher
    # All collections are clean, so this exercises close-time settings persistence without dialogs.
    $window.Width = $window.MinWidth
    Invoke-WindowHandler 'MainWindow_Closing' @($window, [ComponentModel.CancelEventArgs]::new())
    Assert-True ([IO.File]::Exists($configPath)) 'Closing the window saves program settings.'
    [WatchedFilmsTracker.Source.Managers.SettingsManager]::LoadDefaultSettings()
    [WatchedFilmsTracker.Source.Managers.SettingsManager]::LoadSettingsFromConfigFile()
    Assert-True ([WatchedFilmsTracker.Source.Managers.SettingsManager]::WindowWidth -eq $window.MinWidth) 'The compact window width survives saving and reloading settings.'
    Assert-True ([WatchedFilmsTracker.Source.Managers.SettingsManager]::JsonForNewFiles.ToString() -eq 'Yes') 'The new-file JSON preference survives saving and reloading settings.'
    $information.IsSelected = $true
    $statistics.IsExpanded = $true
    Invoke-WindowHandler 'ApplyUserSettingsToTheProgram' @()
    Assert-True ($preferences.IsSelected -and -not $statistics.IsExpanded) 'Reloaded settings restore File Preferences and collapsed statistics.'
    Assert-True (-not [IO.File]::ReadAllText($configPath).Contains('default_date_is_today')) 'Program settings no longer store a global date preference.'
}
finally {
    if ($window -ne $null) {
        $panel = $window.FindName('CollectionStatisticsPanel')
        if ($panel -ne $null) { $panel.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.FrameworkElement]::UnloadedEvent)) }
    }
    Set-Location -LiteralPath $originalLocation
    [Environment]::CurrentDirectory = $originalDirectory
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $originalBase)
    $resolvedRoot = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolvedRoot.StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing cleanup outside the system temporary directory.'
    }
    foreach ($path in @($csvPath, $jsonPath, $configPath)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $resolvedRoot
}
