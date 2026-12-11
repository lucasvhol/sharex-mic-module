[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ShareXDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$ShowStartupNotification
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DeploymentFixture.ps1')
$fixture = Get-MicFixture $ShareXDirectory
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory.' }
$output = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$config = Set-FixturePreferences $fixture 'Win+Alt+K' 'Native'
$trace = Join-Path $config 'trace.csv'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$hook = Join-Path $output 'UiSmokeHook.dll'
& $csc /nologo /target:library "/out:$hook" (Join-Path $PSScriptRoot 'UiSmokeHook.cs')
if ($LASTEXITCODE) { throw 'UI test compilation failed.' }

$start = Get-FixtureStart $fixture
$start.Arguments = $start.Arguments.Replace(' -silent', '')
$start.EnvironmentVariables['SHAREX_MIC_UI_STARTUP'] = $ShowStartupNotification.IsPresent.ToString()
[IO.File]::WriteAllText((Join-Path $config 'settings.json.startup'), $ShowStartupNotification.IsPresent.ToString())
$runtime = Join-Path $fixture 'ShareX.runtimeconfig.json'
$original = [IO.File]::ReadAllBytes($runtime)
$json = Get-Content -LiteralPath $runtime -Raw | ConvertFrom-Json
$properties = $json.runtimeOptions.configProperties
if (!$properties.STARTUP_HOOKS) { throw 'Apply the microphone patch to this fixture before running UI smoke.' }
# Load the UI observer after the production hook. Only the observer uses diagnostic environment values.
$properties.STARTUP_HOOKS += ";$hook"
$start.EnvironmentVariables['SHAREX_MIC_UI_SMOKE'] = $output
$start.EnvironmentVariables['SHAREX_MIC_UI_PREFERENCES'] = $config
$log = Join-Path $output 'ui.log'
$process = $null
try {
    [IO.File]::WriteAllText($runtime, ($json | ConvertTo-Json -Depth 20))
    $process = [Diagnostics.Process]::Start($start)
    $until = [DateTime]::UtcNow.AddSeconds(45)
    do {
        if ($process.HasExited) { throw "ShareX stopped with exit code $($process.ExitCode)." }
        if (Test-Path -LiteralPath $log) {
            $result = Get-Content -LiteralPath $log -Raw
            if ($result -match '(?m)^error ') { throw $result }
            if ($result -match '(?m)^passed\r?$') {
                $traceErrors = Select-String -LiteralPath $trace -Pattern '^\w+_error,'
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
    try {
        if ($process) { try { Stop-Fixture $process } finally { $process.Dispose() } }
    }
    finally {
        [IO.File]::WriteAllBytes($runtime, $original)
        if (Test-Path -LiteralPath $trace) { Copy-Item -LiteralPath $trace -Destination (Join-Path $output 'module.csv') }
    }
}
