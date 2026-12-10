[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$ShareXProcessId,
    [Parameter(Mandatory)][ValidateSet('Stock','Module','WinKey','WinKeyAndModule')][string]$Mode,
    [Parameter(Mandatory)][ValidateSet('Idle','Typing','ToggleStress')][string]$Scenario,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(1, 86400)][int]$Seconds = 300,
    [ValidateRange(1, 60)][int]$Interval = 5
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw 'Choose a new output file for this run.' }
$process = Get-Process -Id $ShareXProcessId
if ($process.ProcessName -ne 'ShareX') { throw 'The target PID must be ShareX.' }
$version = $process.MainModule.FileVersionInfo.ProductVersion
$elapsed = [Diagnostics.Stopwatch]::StartNew()
try {
    do {
        $process.Refresh()
        if ($process.HasExited) { throw 'ShareX exited during measurement.' }
        $sample = [pscustomobject]@{
            UTC = [DateTime]::UtcNow.ToString('o')
            Windows = [Environment]::OSVersion.Version.ToString()
            Processor = $env:PROCESSOR_IDENTIFIER
            ShareX = $version
            Mode = $Mode
            Scenario = $Scenario
            PID = $ShareXProcessId
            ElapsedSeconds = $elapsed.Elapsed.TotalSeconds
            CPUSeconds = $process.TotalProcessorTime.TotalSeconds
            PrivateBytes = $process.PrivateMemorySize64
            WorkingSet = $process.WorkingSet64
            Threads = $process.Threads.Count
            Handles = $process.HandleCount
        }
        $sample | Export-Csv -LiteralPath $Output -Append -NoTypeInformation
        if ($elapsed.Elapsed.TotalSeconds -ge $Seconds) { break }
        Start-Sleep -Seconds $Interval
    } while ($true)
}
finally { $process.Dispose() }
