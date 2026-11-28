param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Debug\net11.0-windows\win-x64\WatchedFilmsTracker.dll')
)

$ErrorActionPreference = 'Stop'
$assemblyPathResolved = (Resolve-Path -LiteralPath $AssemblyPath).Path
$assembly = [Reflection.Assembly]::LoadFrom($assemblyPathResolved)
$service = $assembly.GetType('WatchedFilmsTracker.Source.BackgroundServices.CheckForUpdateService', $true)
$compare = $service.GetMethod('GetUpdateStatus', [Reflection.BindingFlags]'Static,NonPublic')

function Assert-UpdateStatus([string]$Current, [string]$ReleaseTag, [string]$Expected, [string]$Message) {
    $actual = $compare.Invoke($null, [object[]]@($Current, $ReleaseTag)).ToString()
    if ($actual -ne $Expected) { throw "$Message Expected $Expected, received $actual." }
    Write-Output "PASS: $Message"
}

Assert-UpdateStatus '0.15.0-beta.1' '0.14' 'NoUpdate' 'An older stable release does not replace a newer development build.'
Assert-UpdateStatus '0.15.0-beta.1' 'v0.15.0' 'UpdateAvailable' 'A stable release replaces a prerelease with the same numeric version.'
Assert-UpdateStatus '0.15.0-beta.1' '0.15' 'UpdateAvailable' 'Historic two-part stable tags replace a prerelease with the same numeric version.'
Assert-UpdateStatus '0.15.0' '0.15' 'NoUpdate' 'Omitted patch components are equivalent to zero.'
Assert-UpdateStatus '0.15.0' '0.15.0.0' 'NoUpdate' 'Omitted revision components are equivalent to zero.'
Assert-UpdateStatus '0.15.0' 'V0.16' 'UpdateAvailable' 'A newer stable release supports the optional version prefix.'
Assert-UpdateStatus '0.15.0' 'v0.15.0.1' 'UpdateAvailable' 'Historic four-part tags retain their revision ordering.'
Assert-UpdateStatus '0.15.0+local-commit' '0.15.0+release-commit' 'NoUpdate' 'Build metadata does not change version ordering.'
Assert-UpdateStatus '0.15.0-beta.1+local-commit' '0.15.0+release-commit' 'UpdateAvailable' 'Build metadata preserves prerelease-to-stable ordering.'
Assert-UpdateStatus '0.15.0' '0.16.0-beta.1' 'ErrorChecking' 'Prerelease remote tags are rejected by the stable-only checker.'
Assert-UpdateStatus '0.15.0' 'release-0.16.0' 'ErrorChecking' 'Arbitrary text around a release version is rejected.'
Assert-UpdateStatus '0.15.0' '0.16.0.0.1' 'ErrorChecking' 'Tags with more than four numeric components are rejected.'
Assert-UpdateStatus 'invalid' '0.16.0' 'ErrorChecking' 'An invalid current version reports a comparison error.'
Assert-UpdateStatus '0.15.0' '' 'ErrorChecking' 'An empty release tag reports a comparison error.'
