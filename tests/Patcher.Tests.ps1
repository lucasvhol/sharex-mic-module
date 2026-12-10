[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$StockDirectory,
    [Parameter(Mandatory)][string]$Patcher,
    [Parameter(Mandatory)][string]$WinKeyPatcher
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DeploymentFixture.ps1')
$source = Get-MicFixture $StockDirectory
$mic = (Resolve-Path -LiteralPath $Patcher).Path
$winKey = (Resolve-Path -LiteralPath $WinKeyPatcher).Path
$fixture = Join-Path (Split-Path $source -Parent) ("deployment-test-" + [Guid]::NewGuid().ToString('N'))
Copy-Item -LiteralPath $source -Destination $fixture -Recurse
$fixture = Get-MicFixture $fixture
$runtime = Join-Path $fixture 'ShareX.runtimeconfig.json'
$store = Join-Path $fixture '.sharex-mic'
$manifest = Join-Path $store 'manifest.json'
$journal = Join-Path $store 'journal.json'
$original = [IO.File]::ReadAllBytes($runtime)
$stockHash = (Get-FileHash -LiteralPath $runtime).Hash

function Invoke-Mic([int]$Code, [string[]]$Arguments) {
    & $mic -ShareXPath $fixture @Arguments
    if ($LASTEXITCODE -ne $Code) { throw "Mic $Arguments exited $LASTEXITCODE, expected $Code." }
}

function Invoke-WinKey([string]$Mode, [int]$Code) {
    $file = Join-Path $fixture 'winkey-test.log'
    $start = [Diagnostics.ProcessStartInfo]::new($winKey)
    $start.UseShellExecute = $false
    # Run the released EXE with the test user's ordinary rights on the disposable copy.
    $start.EnvironmentVariables['__COMPAT_LAYER'] = 'RunAsInvoker'
    foreach ($argument in $Mode, $fixture, "--log=$file") { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(30000)) { throw "WinKey $Mode timed out." }
        if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file }
        if ($process.ExitCode -ne $Code) { throw "WinKey $Mode exited $($process.ExitCode), expected $Code." }
    }
    finally { $process.Dispose() }
}

function Assert-Hash([string]$File, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $File).Hash -ne $Expected) { throw "Unexpected changes in $File." }
}

Invoke-Mic 1 '-Check'
Invoke-Mic 0
$applied = (Get-FileHash -LiteralPath $runtime).Hash
Invoke-Mic 0
Assert-Hash $runtime $applied
Invoke-WinKey '--patch' 0
Invoke-Mic 0 '-Check'
Assert-Hash $runtime $applied
$winKeyBackups = @{}
foreach ($name in 'ShareX.dll', 'ShareX.HelpersLib.dll') {
    $file = Join-Path $fixture "$name.bak"
    $winKeyBackups[$file] = (Get-FileHash -LiteralPath $file).Hash
}
Invoke-Mic 0 '-Restore'
Assert-Hash $runtime $stockHash
foreach ($file in $winKeyBackups.Keys) { Assert-Hash $file $winKeyBackups[$file] }
Invoke-WinKey '--check' 0

# WinKey is already applied. Apply microphone, then restore WinKey first.
Invoke-Mic 0
Invoke-WinKey '--restore' 0
Invoke-WinKey '--check' 10
Invoke-Mic 0 '-Check'
Assert-Hash $runtime $applied
Invoke-WinKey '--patch' 0
Invoke-Mic 0 '-Check'
Invoke-WinKey '--restore' 0
Invoke-Mic 0 '-Restore'
Assert-Hash $runtime $stockHash

# Existing arbitrary hooks and additional AppContext values must survive round trips.
$json = [Text.Encoding]::UTF8.GetString($original) | ConvertFrom-Json -AsHashtable
$properties = $json.runtimeOptions.configProperties
$properties.STARTUP_HOOKS = 'ExistingHook;;OtherHook'
$properties['Example.IndependentSetting'] = $true
[IO.File]::WriteAllText($runtime, ($json | ConvertTo-Json -Depth 20))
$customHash = (Get-FileHash -LiteralPath $runtime).Hash
Invoke-Mic 0
Invoke-Mic 0 '-Check'
Invoke-Mic 0 '-Restore'
Assert-Hash $runtime $customHash
Invoke-Mic 0
$json = Get-Content -LiteralPath $runtime -Raw | ConvertFrom-Json -AsHashtable
$json.runtimeOptions.configProperties.STARTUP_HOOKS += ';LaterHook'
[IO.File]::WriteAllText($runtime, ($json | ConvertTo-Json -Depth 20))
Invoke-Mic 0 '-Restore'
$props = (Get-Content -LiteralPath $runtime -Raw | ConvertFrom-Json -AsHashtable).runtimeOptions.configProperties
if ($props.STARTUP_HOOKS -ne 'ExistingHook;;OtherHook;LaterHook' -or $props['Example.IndependentSetting'] -ne $true) {
    throw 'Restore did not preserve third-party settings and hooks.'
}
[IO.File]::WriteAllBytes($runtime, $original)

# Simulate both sides of an interruption during atomic runtime replacement.
Invoke-Mic 0
$payloadState = [IO.File]::ReadAllBytes($manifest)
$patched = [IO.File]::ReadAllBytes($runtime)
$interrupted = @{
    Before = [Convert]::ToBase64String($original)
    After = [Convert]::ToBase64String($patched)
    PreviousManifest = $null
    NextManifest = [Convert]::ToBase64String($payloadState)
} | ConvertTo-Json
foreach ($phase in 'Before', 'After') {
    if ($phase -eq 'After') { Invoke-Mic 0 }
    if ($phase -eq 'Before') { [IO.File]::WriteAllBytes($runtime, $original) }
    Remove-Item -LiteralPath $manifest
    [IO.File]::WriteAllText($journal, $interrupted)
    Invoke-Mic 2 '-Check'
    Invoke-Mic 0 '-Restore'
    if (Test-Path -LiteralPath $journal) { throw 'Recovery journal was left behind.' }
    Assert-Hash $runtime $stockHash
}

# A reinstall may replace runtimeconfig and leave the old patch directory behind.
Invoke-Mic 0
[IO.File]::WriteAllBytes($runtime, $original)
Invoke-Mic 1 '-Check'
Invoke-Mic 0
Invoke-Mic 0 '-Check'
Invoke-Mic 0 '-Restore'
Assert-Hash $runtime $stockHash

# Verify payload loss is detected and restoration still makes ShareX launchable.
Invoke-Mic 0
$hook = (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).Hook
if (!$hook.StartsWith($store + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected fixture hook path.' }
Remove-Item -LiteralPath $hook
Invoke-Mic 2 '-Check'
Invoke-Mic 0 '-Restore'
Assert-Hash $runtime $stockHash

# Reject an unsupported host before writing runtimeconfig or another project's backups.
$hostAssembly = Join-Path $fixture 'ShareX.dll'
Add-Content -LiteralPath $hostAssembly -Value 'unsupported test fixture'
Invoke-Mic 2 '-Check'
Invoke-Mic 2
Assert-Hash $runtime $stockHash
foreach ($file in $winKeyBackups.Keys) { Assert-Hash $file $winKeyBackups[$file] }
"Deployment matrix passed in $fixture"
exit 0
