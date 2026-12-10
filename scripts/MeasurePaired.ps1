[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ShareXDirectory,
    [Parameter(Mandatory)][string]$Patcher,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateRange(1, 100)][int]$Trials = 5,
    [ValidateRange(0, 3600)][int]$IdleSeconds = 300,
    [ValidateRange(0, 60)][int]$SettleSeconds = 15
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Compatibility.ps1')
. (Join-Path $root 'tests\DeploymentFixture.ps1')
$fixture = Get-MicFixture $ShareXDirectory
$Patcher = (Resolve-Path -LiteralPath $Patcher).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory.' }
& $Patcher -Check -ShareXPath $fixture
if ($LASTEXITCODE -ne 1) { throw 'The benchmark requires a compatible fixture with the microphone patch absent.' }
$runtime = Join-Path $fixture 'ShareX.runtimeconfig.json'
$original = [IO.File]::ReadAllBytes($runtime)
$layout = Get-MicLayout $fixture
$stockMode = if ($layout -eq 'stock') { 'Stock' } else { 'WinKey' }
$micMode = if ($layout -eq 'stock') { 'Module' } else { 'WinKeyAndModule' }
$output = (New-Item -Path $OutputDirectory -ItemType Directory).FullName
$config = Set-FixturePreferences $fixture 'Ctrl+Shift+F11' 'Native'
$trace = Join-Path $config 'trace.csv'
& $Patcher -ShareXPath $fixture
if ($LASTEXITCODE) { throw 'Could not prepare the patched benchmark fixture.' }
$patched = [IO.File]::ReadAllBytes($runtime)

function Get-StartupLog {
    $log = Get-ChildItem (Join-Path $fixture 'ShareX\Logs') -Filter 'ShareX-Log-*.txt' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($log) { Get-Content -LiteralPath $log.FullName -Tail 250 | Where-Object { $_ -match 'Startup time: \d+ ms' } | Select-Object -Last 1 }
}

try {
    for ($trial = 1; $trial -le $Trials; $trial++) {
        $modes = if ($trial % 2) { $stockMode, $micMode } else { $micMode, $stockMode }
        foreach ($mode in $modes) {
            $stem = Join-Path $output "$trial-$mode"
            $previous = Get-StartupLog
            if (Test-Path -LiteralPath $trace) { Remove-Item -LiteralPath $trace }
            if ($mode -eq $micMode) { [IO.File]::WriteAllBytes($runtime, $patched) }
            else { [IO.File]::WriteAllBytes($runtime, $original) }
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $process = [Diagnostics.Process]::Start((Get-FixtureStart $fixture))
            try {
                $deadline = [DateTime]::UtcNow.AddSeconds(60)
                do {
                    if ($process.HasExited) { throw "ShareX exited during startup with code $($process.ExitCode)." }
                    $startup = Get-StartupLog
                    $ready = $mode -ne $micMode -or ((Test-Path -LiteralPath $trace) -and
                        (Select-String -LiteralPath $trace -Pattern '^ready,' -Quiet))
                    if ($startup -and $startup -ne $previous -and $ready) { break }
                    Start-Sleep -Milliseconds 25
                } while ([DateTime]::UtcNow -lt $deadline)
                if (!$ready -or !$startup -or $startup -eq $previous) { throw "Startup did not complete for $trial $mode." }
                if ($startup -match 'Startup time: (\d+) ms') {
                    [pscustomobject]@{ Trial = $trial; Mode = $mode; ShareXStartupMs = [int]$Matches[1]; LaunchToObservedReadyMs = $clock.ElapsedMilliseconds } |
                        Export-Csv -LiteralPath (Join-Path $output 'startup.csv') -Append -NoTypeInformation
                }
                if ($IdleSeconds) {
                    Start-Sleep -Seconds $SettleSeconds
                    & (Join-Path $PSScriptRoot 'Measure.ps1') -ShareXProcessId $process.Id -Mode $mode -Scenario Idle -Output "$stem.csv" -Seconds $IdleSeconds
                }
            }
            finally {
                try { Stop-Fixture $process }
                finally {
                    $process.Dispose()
                    if (Test-Path -LiteralPath $trace) { Copy-Item -LiteralPath $trace -Destination "$stem.trace" }
                }
            }
        }
    }
}
finally {
    [IO.File]::WriteAllBytes($runtime, $patched)
    & $Patcher -Restore -ShareXPath $fixture
    if ($LASTEXITCODE) { throw 'Could not restore the benchmark fixture.' }
}
