[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ShareXDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$artifacts = (Resolve-Path (Join-Path $root 'artifacts')).Path
$fixture = (Resolve-Path -LiteralPath $ShareXDirectory).Path
if (!$fixture.StartsWith($artifacts + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a disposable ShareX fixture under artifacts.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory.' }
$output = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$module = (Resolve-Path -LiteralPath (Join-Path $artifacts 'module\ShareXMic.dll')).Path
if (!('HostWindows' -as [type])) { Add-Type -Path (Join-Path $root 'tools\HostWindows.cs') }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$hook = Join-Path $output 'UiSmokeHook.dll'
& $csc /nologo /target:library "/out:$hook" (Join-Path $PSScriptRoot 'UiSmokeHook.cs')
if ($LASTEXITCODE) { throw 'UI test compilation failed.' }

$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = Join-Path $fixture 'ShareX.exe'
$start.WorkingDirectory = $fixture
$start.Arguments = '-multi -portable -silent -NoHotkeys'
$start.UseShellExecute = $false
$start.EnvironmentVariables['DOTNET_STARTUP_HOOKS'] = "$module;$hook"
$start.EnvironmentVariables['SHAREX_MIC_OPTIONS'] = '6,122,2,Native,0,Off,0'
$start.EnvironmentVariables['SHAREX_MIC_TRACE'] = Join-Path $output 'module.csv'
$start.EnvironmentVariables['SHAREX_MIC_FEEDBACK_PATH'] = Join-Path $output 'settings.json.feedback'
$start.EnvironmentVariables['SHAREX_MIC_UI_SMOKE'] = $output
$log = Join-Path $output 'ui.log'
$process = [Diagnostics.Process]::Start($start)
try {
    $until = [DateTime]::UtcNow.AddSeconds(35)
    do {
        if ($process.HasExited) { throw "ShareX stopped with exit code $($process.ExitCode)." }
        if (Test-Path -LiteralPath $log) {
            $result = Get-Content -LiteralPath $log -Raw
            if ($result -match '(?m)^error ') { throw $result }
            if ($result -match '(?m)^passed\r?$') {
                $traceErrors = Select-String -LiteralPath $start.EnvironmentVariables['SHAREX_MIC_TRACE'] -Pattern '^\w+_error,'
                if ($traceErrors) { throw ($traceErrors -join [Environment]::NewLine) }
                $result
                return
            }
        }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $until)
    throw 'The UI smoke test did not finish.'
}
finally {
    if (!$process.HasExited) {
        if (![HostWindows]::CloseShareXHost([uint32]$process.Id)) { $null = $process.CloseMainWindow() }
        if (!$process.WaitForExit(2500)) { $process.Kill(); $process.WaitForExit() }
    }
    if (Test-Path $start.EnvironmentVariables['SHAREX_MIC_TRACE']) {
        Get-Content -LiteralPath $start.EnvironmentVariables['SHAREX_MIC_TRACE']
    }
    $process.Dispose()
}
