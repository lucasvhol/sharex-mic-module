[CmdletBinding()]
param(
    [string]$SettingsFile = (Join-Path $PSScriptRoot 'settings.json'),
    [string]$Trace,
    [switch]$SignIn,
    [switch]$Isolated,
    [switch]$PassThru
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Compatibility.ps1')
$SettingsFile = (Resolve-Path -LiteralPath $SettingsFile).ProviderPath
$settings = Get-Content -LiteralPath $SettingsFile -Raw | ConvertFrom-Json
$directory = (Resolve-Path -LiteralPath $settings.ShareXDirectory).ProviderPath
$exe = Join-Path $directory 'ShareX.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "ShareX.exe missing from $directory" }

if (!$Isolated -and (Get-Process -Name ShareX -ErrorAction SilentlyContinue)) {
    $message = 'Close the running ShareX instance, then open the module shortcut again.'
    if ($SignIn) { Write-Warning $message }
    else {
        Add-Type -AssemblyName System.Windows.Forms
        [void][Windows.Forms.MessageBox]::Show($message, 'ShareX Microphone')
    }
    return
}

$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = $exe
$start.WorkingDirectory = $directory
$start.UseShellExecute = $false
if ($Isolated) { $start.Arguments = '-multi -portable -silent -NoHotkeys' }
elseif ($SignIn) { $start.Arguments = '-silent' }

try {
    $null = Get-MicLayout $directory
    $feedbackFile = "$SettingsFile.feedback"
    if (Test-Path -LiteralPath $feedbackFile -PathType Leaf) {
        try { $settings.Feedback = ConvertTo-MicFeedback (Get-Content -LiteralPath $feedbackFile -Raw).Trim() }
        catch { Write-Warning "Unable to load the microphone feedback preference. $($_.Exception.Message)" }
    }
    $options = ConvertTo-MicOptions $settings
    $showReady = [int](!$SignIn -and !$Isolated)
    $hook = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'ShareXMic.dll')).ProviderPath
    if ($hook.Contains(';')) { throw 'The module path cannot contain a semicolon.' }
    if ($Trace) { $Trace = [IO.Path]::GetFullPath($Trace) }
    $existing = $start.EnvironmentVariables['DOTNET_STARTUP_HOOKS']
    $start.EnvironmentVariables['DOTNET_STARTUP_HOOKS'] = (@($existing, $hook) | Where-Object { $_ }) -join ';'
    $start.EnvironmentVariables['SHAREX_MIC_OPTIONS'] = "$options,$showReady"
    $start.EnvironmentVariables['SHAREX_MIC_FEEDBACK_PATH'] = $feedbackFile
    if ($Trace) { $start.EnvironmentVariables['SHAREX_MIC_TRACE'] = $Trace }
}
catch {
    $message = "ShareX will open without the microphone module. $($_.Exception.Message)"
    if ($Isolated) { throw }
    if ($SignIn) { Write-Warning $message }
    else {
        Add-Type -AssemblyName System.Windows.Forms
        [void][Windows.Forms.MessageBox]::Show($message, 'ShareX Microphone')
    }
}
$process = [Diagnostics.Process]::Start($start)
if ($PassThru) { $process }
else { $process.Dispose() }
