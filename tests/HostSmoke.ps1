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
. (Join-Path $PSScriptRoot 'DeploymentFixture.ps1')
$fixture = Get-MicFixture $ShareXDirectory
if (Test-Path -LiteralPath $Trace) { throw 'Choose a new trace file.' }
$config = Set-FixturePreferences $fixture $Shortcut $Route
$traceFile = Join-Path $config 'trace.csv'
$process = [Diagnostics.Process]::Start((Get-FixtureStart $fixture))
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    do {
        if ($process.HasExited) { throw "ShareX exited with code $($process.ExitCode)." }
        if (Test-Path -LiteralPath $traceFile) {
            $events = @(Get-Content -LiteralPath $traceFile)
            $failure = $events | Where-Object { $_ -match '^\w+_error,' } | Select-Object -First 1
            if ($failure) { throw $failure }
            if ($events -match '^ready,') { break }
        }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    if (!($events -match '^ready,')) { throw 'ShareX did not signal module readiness. Dismiss onboarding in this disposable profile before retrying.' }
    if ($SampleSeconds) {
        & (Join-Path $root 'scripts\Measure.ps1') -ShareXProcessId $process.Id -Mode Module -Scenario Idle -Output "$Trace.idle.csv" -Seconds $SampleSeconds
    }
}
finally {
    try { Stop-Fixture $process }
    finally {
        $process.Dispose()
        if (Test-Path -LiteralPath $traceFile) { Copy-Item -LiteralPath $traceFile -Destination $Trace }
    }
}
$events = @(Get-Content -LiteralPath $Trace)
if (@($events -match '^loaded,').Count -ne 1 -or @($events -match '^ready,').Count -ne 1 -or
    @($events -match '^disposed,').Count -ne 1) { throw ('Expected one load, attachment and disposal. ' + ($events -join ' | ')) }
$events
