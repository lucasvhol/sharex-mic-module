[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ShareXDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateRange(1, 100)][int]$Trials = 5,
    [ValidateRange(0, 3600)][int]$IdleSeconds = 300,
    [ValidateRange(0, 60)][int]$SettleSeconds = 15
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Compatibility.ps1')
$artifacts = (Resolve-Path -LiteralPath (Join-Path $root 'artifacts')).ProviderPath
$fixture = (Resolve-Path -LiteralPath $ShareXDirectory).ProviderPath
if (!$fixture.StartsWith($artifacts + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a disposable ShareX fixture under artifacts.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory.' }
$layout = Get-MicLayout $fixture
$stockMode = if ($layout -eq 'stock') { 'Stock' } else { 'WinKey' }
$micMode = if ($layout -eq 'stock') { 'Module' } else { 'WinKeyAndModule' }
if (!('HostWindows' -as [type])) { Add-Type -Path (Join-Path $root 'tools\HostWindows.cs') }
$output = (New-Item -Path $OutputDirectory -ItemType Directory).FullName
$config = Join-Path $output 'measurement-settings.json'
@{
    ShareXDirectory = $fixture
    Shortcut = 'Ctrl+Shift+F11'
    Role = 'Communications'
    Route = 'Native'
    Feedback = $false
    Sound = $false
} | ConvertTo-Json | Set-Content -LiteralPath $config -Encoding UTF8

function Get-StartupLog {
    $log = Get-ChildItem (Join-Path $fixture 'ShareX\Logs') -Filter 'ShareX-Log-*.txt' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($log) { Get-Content -LiteralPath $log.FullName -Tail 250 | Where-Object { $_ -match 'Startup time: \d+ ms' } | Select-Object -Last 1 }
}

for ($trial = 1; $trial -le $Trials; $trial++) {
    $modes = if ($trial % 2) { $stockMode, $micMode } else { $micMode, $stockMode }
    foreach ($mode in $modes) {
        $stem = Join-Path $output "$trial-$mode"
        $previous = Get-StartupLog
        $process = $null
        try {
            if ($mode -eq $micMode) {
                $process = & "$artifacts\module\Launch.ps1" -SettingsFile $config -Trace "$stem.trace" -Isolated -PassThru
            }
            else {
                $start = New-Object Diagnostics.ProcessStartInfo
                $start.FileName = Join-Path $fixture 'ShareX.exe'
                $start.WorkingDirectory = $fixture
                $start.Arguments = '-multi -portable -silent -NoHotkeys'
                $start.UseShellExecute = $false
                $process = [Diagnostics.Process]::Start($start)
            }
            $deadline = [DateTime]::UtcNow.AddSeconds(60)
            do {
                if ($process.HasExited) { throw "ShareX exited during startup with code $($process.ExitCode)." }
                $startup = Get-StartupLog
                $ready = $mode -ne $micMode -or ((Test-Path -LiteralPath "$stem.trace") -and
                    (Select-String -LiteralPath "$stem.trace" -Pattern '^ready,' -Quiet))
                if ($startup -and $startup -ne $previous -and $ready) { break }
                Start-Sleep -Milliseconds 200
            } while ([DateTime]::UtcNow -lt $deadline)
            if (!$ready -or !$startup -or $startup -eq $previous) { throw "Startup did not complete for $trial $mode." }
            if ($startup -match 'Startup time: (\d+) ms') {
                [pscustomobject]@{ Trial = $trial; Mode = $mode; ShareXStartupMs = [int]$Matches[1] } |
                    Export-Csv -LiteralPath (Join-Path $output 'startup.csv') -Append -NoTypeInformation
            }
            if ($IdleSeconds) {
                Start-Sleep -Seconds $SettleSeconds
                & (Join-Path $PSScriptRoot 'Measure.ps1') -ShareXProcessId $process.Id -Mode $mode -Scenario Idle `
                    -Output "$stem.csv" -Seconds $IdleSeconds
            }
        }
        finally {
            if ($process) {
                if (!$process.HasExited) {
                    if (![HostWindows]::CloseShareXHost([uint32]$process.Id)) { $null = $process.CloseMainWindow() }
                    if (!$process.WaitForExit(2500)) { $process.Kill(); $process.WaitForExit() }
                }
                $process.Dispose()
            }
        }
    }
}
