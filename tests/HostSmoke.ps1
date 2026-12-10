[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ShareXDirectory,
    [Parameter(Mandatory)][string]$Trace,
    [ValidateSet('Native', 'Hook')][string]$Route = 'Native',
    [string]$Shortcut = 'Ctrl+Shift+F11',
    [ValidateRange(0, 3600)][int]$SampleSeconds = 0
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fixture = (Resolve-Path -LiteralPath $ShareXDirectory).ProviderPath
$artifacts = (Resolve-Path -LiteralPath (Join-Path $root 'artifacts')).ProviderPath
if (!$fixture.StartsWith($artifacts + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Copy ShareX into a disposable directory under artifacts before running this test.'
}
$package = Join-Path $artifacts 'module'
if (Test-Path -LiteralPath $Trace) { throw 'Choose a new trace file.' }
if (!('HostWindows' -as [type])) { Add-Type -Path (Join-Path $root 'tools\HostWindows.cs') }
$settings = [IO.Path]::GetTempFileName()
try {
    @{
        ShareXDirectory = $fixture
        Shortcut = $Shortcut
        Role = 'Communications'
        Route = $Route
        Sound = $false
        Feedback = $false
    } | ConvertTo-Json | Set-Content -LiteralPath $settings -Encoding UTF8

    $process = & (Join-Path $package 'Launch.ps1') -SettingsFile $settings -Isolated -Trace $Trace -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    do {
        if ($process.HasExited) { throw "ShareX exited with code $($process.ExitCode)." }
        if (Test-Path -LiteralPath $Trace) {
            $events = @(Get-Content -LiteralPath $Trace)
            $failure = $events | Where-Object { $_ -match '^\w+_error,' } | Select-Object -First 1
            if ($failure) { throw $failure }
            $ready = $events | Where-Object { $_ -match '^ready,' } | Select-Object -First 1
            if ($ready) {
                $ready
                if ($SampleSeconds) {
                    & (Join-Path $root 'scripts\Measure.ps1') -ShareXProcessId $process.Id -Mode Module `
                        -Scenario Idle -Output "$Trace.idle.csv" -Seconds $SampleSeconds
                }
                return
            }
        }
        Start-Sleep -Milliseconds 150
    } while ([DateTime]::UtcNow -lt $deadline)
    throw 'ShareX did not signal module readiness.'
}
finally {
    if ($process) {
        if (!$process.HasExited) {
            if (![HostWindows]::CloseShareXHost([uint32]$process.Id)) { $null = $process.CloseMainWindow() }
            if (!$process.WaitForExit(2500)) { $process.Kill(); $process.WaitForExit() }
        }
        $process.Dispose()
    }
    Remove-Item -LiteralPath $settings
}
