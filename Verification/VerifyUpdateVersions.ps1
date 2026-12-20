param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
$assemblyPathResolved = (Resolve-Path -LiteralPath $AssemblyPath).Path
$assembly = [Reflection.Assembly]::LoadFrom($assemblyPathResolved)
[void][Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $assemblyPathResolved) 'Octokit.dll'))
$service = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.CheckForUpdateService', $true)
$selectUpdates = $service.GetMethod('SelectUpdates', [Reflection.BindingFlags]'Static,NonPublic')

function New-TestRelease([string]$Tag, [switch]$Prerelease, [switch]$Draft,
                         [string]$Page = "https://github.com/OskarKamil/WatchedFilmsWPF/releases/tag/$Tag") {
    return [Octokit.Release]::new('', $Page, '', '', 1, '', $Tag, '', '', '', $Draft.IsPresent, $Prerelease.IsPresent,
        [DateTimeOffset]::UtcNow, [DateTimeOffset]::UtcNow, $null, '', '', $null)
}

function Get-TestUpdates([string]$Current, [Octokit.Release[]]$Releases) {
    return ,$selectUpdates.Invoke($null, [object[]]@($Current, $Releases))
}

function Assert-Updates([string]$Current, [Octokit.Release[]]$Releases, [string]$Expected, [string]$Message) {
    $actual = try {
        $updates = Get-TestUpdates $Current $Releases
        ($updates | ForEach-Object DisplayName) -join ', '
    }
    catch [IO.InvalidDataException] { 'Error' }

    if ($actual -cne $Expected) { throw "$Message Expected '$Expected', received '$actual'." }
    Write-Output "PASS: $Message"
}

Assert-Updates '0.15.0-beta.1' (New-TestRelease '0.14') '' 'Older stable releases do not replace a newer beta.'
Assert-Updates '0.15.0-beta.1' (New-TestRelease 'v0.15.0') '0.15.0 Stable' 'Stable replaces a beta with the same numeric version.'
Assert-Updates '0.15.0-beta.1' (New-TestRelease '0.15') '0.15 Stable' 'Two-part stable tags replace a beta with the same numeric version.'
Assert-Updates '0.15.0' (New-TestRelease '0.15') '' 'Omitted patch components are equivalent to zero.'
Assert-Updates '0.15.0' (New-TestRelease '0.15.0.0') '' 'Omitted revision components are equivalent to zero.'
Assert-Updates '0.15.0' (New-TestRelease 'V0.16') '0.16 Stable' 'Version prefixes are optional.'
Assert-Updates '0.15.0' (New-TestRelease 'v0.15.0.1') '0.15.0.1 Stable' 'Four-part tags retain revision ordering.'
Assert-Updates '0.15.0+local-commit' (New-TestRelease '0.15.0+release-commit') '' 'Build metadata does not change ordering.'
Assert-Updates '0.15.0-beta.1+local-commit' (New-TestRelease '0.15.0+release-commit') '0.15.0 Stable' 'Build metadata preserves prerelease ordering.'
Assert-Updates '0.15.0' (New-TestRelease 'release-0.16.0') 'Error' 'Unrecognised tags cannot produce a false up-to-date message.'
Assert-Updates '0.15.0' (New-TestRelease '0.16.0.0.1') 'Error' 'Tags with more than four numeric components are rejected.'
Assert-Updates 'invalid' (New-TestRelease '0.16.0') 'Error' 'An invalid current version reports a comparison error.'
Assert-Updates '0.15.0' (New-TestRelease '') 'Error' 'An empty release tag reports a comparison error.'

$feed = @(
    New-TestRelease '0.16beta' -Prerelease
    New-TestRelease '0.17' -Draft
    New-TestRelease '0.15-beta.3' -Prerelease
    New-TestRelease 'v0.15'
    New-TestRelease '0.14.1'
    New-TestRelease 'invalid'
    New-TestRelease '0.18' -Page 'file:///invalid'
)
Assert-Updates '0.14' $feed '0.15 Stable, 0.16 Beta' 'Stable appears first and the latest beta is optional, regardless of feed order.'
$both = Get-TestUpdates '0.14' $feed
if ($both[0].Page.AbsoluteUri -cne $feed[3].HtmlUrl -or $both[1].Page.AbsoluteUri -cne $feed[0].HtmlUrl) {
    throw 'The two choices must retain their own GitHub release URLs.'
}
Write-Output 'PASS: Each choice links to its own GitHub release.'
Assert-Updates '0.15' $feed '0.16 Beta' 'A newer beta is shown on its own when stable is current.'
Assert-Updates '0.16.0-beta' $feed '' 'Equivalent compact and hyphenated beta tags do not repeat the offer.'
Assert-Updates '0.16' $feed '' 'A stable build never offers a beta of the same version.'
Assert-Updates '0.14' @((New-TestRelease '0.15-beta.2'), (New-TestRelease '0.15')) '0.15 Stable' 'Stable supersedes an earlier beta.'
Assert-Updates '0.14' @((New-TestRelease '0.15beta'), (New-TestRelease '0.16')) '0.16 Stable' 'Older betas are hidden when a newer stable is available.'
Assert-Updates '0.16-beta.2' @((New-TestRelease 'v0.16-beta.10'), (New-TestRelease '0.16beta3')) '0.16 Beta 10' 'Beta iterations compare numerically even without GitHub prerelease flags.'
Assert-Updates '0.16-beta.10' (New-TestRelease '0.16-beta.2' -Prerelease) '' 'An older beta cannot replace a newer one.'
Assert-Updates '0.16.0-snapshot' (New-TestRelease '0.16.0-beta.1') '0.16.0 Beta 1' 'A beta can replace a development snapshot.'
Assert-Updates '0.16.0-rc.1' (New-TestRelease '0.16.0-beta.2') '' 'A beta does not replace a release candidate.'
Assert-Updates '0.14' (New-TestRelease '0.15' -Prerelease) '0.15 Preview' 'A numeric prerelease is never labelled stable.'
Assert-Updates '0.14' @((New-TestRelease '0.15-alpha.1'), (New-TestRelease '0.16-snapshot')) '' 'Non-beta development builds are not offered.'
Assert-Updates '0.14' @() '' 'An empty feed offers no updates.'

$simulate = $service.GetMethod('Simulate', [Reflection.BindingFlags]'Static,NonPublic')
if ($assembly.GetCustomAttributes([Reflection.AssemblyConfigurationAttribute], $false)[0].Configuration -eq 'Debug') {
    $bothUpdates = $simulate.Invoke($null, @('0.14', $true, $true))
    $nextBeta = $simulate.Invoke($null, @('1.9.0-beta.9', $false, $true))
    if (($bothUpdates.DisplayName -join ', ') -ne '0.15 Stable, 0.16 Beta 1' -or
        $nextBeta[0].DisplayName -ne '1.9.0 Beta 10') { throw 'Unexpected simulated version.' }
    Write-Output 'PASS: Simulations use the installed minor version and advance an installed beta number.'
}
elseif ($null -ne $simulate) { throw 'Simulation code must be excluded from Release builds.' }
