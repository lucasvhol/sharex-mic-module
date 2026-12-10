[CmdletBinding()]
param(
    [string]$ShareXDirectory = (Join-Path $env:ProgramFiles 'ShareX'),
    [string]$Shortcut = 'Win+Alt+K',
    [ValidateSet('Communications', 'Multimedia')][string]$Role = 'Communications',
    [ValidateSet('Native', 'Hook')][string]$Route = 'Native',
    [switch]$Sound,
    [ValidateSet('Compact', 'Detailed', 'Off')][string]$Feedback = 'Compact',
    [switch]$QuietFeedback,
    [switch]$AtSignIn,
    [switch]$Remove
)
$ErrorActionPreference = 'Stop'
$install = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'ShareXMicPhase0'
$programs = [Environment]::GetFolderPath('Programs')
$startup = [Environment]::GetFolderPath('Startup')
$link = Join-Path $programs 'ShareX Microphone.lnk'
$signIn = Join-Path $startup 'ShareX Microphone.lnk'
$owned = 'ShareXMic.dll', 'Launch.ps1', 'Compatibility.ps1', 'compatibility.json', 'settings.json.feedback', 'settings.json.hotkeys', 'settings.json'
$marker = Join-Path $install 'settings.json'
$launcher = Join-Path $install 'Launch.ps1'

function Assert-MicShortcutOwner([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return }
    $shell = New-Object -ComObject WScript.Shell
    $existing = $shell.CreateShortcut($Path)
    if ($existing.WorkingDirectory -ne $install -or
        !$existing.Arguments.Contains('-File "' + $launcher + '"')) {
        throw "A different shortcut already uses $Path."
    }
}

if (Get-Process -Name ShareX -ErrorAction SilentlyContinue) {
    throw 'Close ShareX before changing the module installation.'
}
if ($Remove) {
    if (!(Test-Path -LiteralPath $marker)) { return }
    Assert-MicShortcutOwner $link
    Assert-MicShortcutOwner $signIn
    foreach ($path in @($link, $signIn) + @($owned | ForEach-Object { Join-Path $install $_ })) {
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    if (!(Get-ChildItem -LiteralPath $install -Force)) { Remove-Item -LiteralPath $install }
    return
}

. (Join-Path $PSScriptRoot 'Compatibility.ps1')
if ($QuietFeedback -and $PSBoundParameters.ContainsKey('Feedback') -and $Feedback -ne 'Off') {
    throw 'Choose either -QuietFeedback or a feedback mode.'
}
$feedbackFile = "$marker.feedback"
if (Test-Path -LiteralPath $marker) {
    $previous = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    if (!$PSBoundParameters.ContainsKey('ShareXDirectory')) { $ShareXDirectory = $previous.ShareXDirectory }
    if (!$PSBoundParameters.ContainsKey('Shortcut')) { $Shortcut = $previous.Shortcut }
    if (!$PSBoundParameters.ContainsKey('Role')) { $Role = $previous.Role }
    if (!$PSBoundParameters.ContainsKey('Route')) { $Route = $previous.Route }
    if (!$PSBoundParameters.ContainsKey('Sound')) { $Sound = [bool]$previous.Sound }
    if (!$PSBoundParameters.ContainsKey('AtSignIn')) { $AtSignIn = Test-Path -LiteralPath $signIn -PathType Leaf }
}
if ($QuietFeedback) { $Feedback = 'Off' }
elseif (!$PSBoundParameters.ContainsKey('Feedback') -and $previous) {
    $Feedback = ConvertTo-MicFeedback $previous.Feedback
}
$directory = (Resolve-Path -LiteralPath $ShareXDirectory).ProviderPath
$null = Get-MicLayout $directory
$settings = [pscustomobject]@{
    ShareXDirectory = $directory
    Shortcut = $Shortcut
    Role = $Role
    Route = $Route
    Sound = [bool]$Sound
    Feedback = $Feedback
}
$null = ConvertTo-MicOptions $settings
if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'ShareXMic.dll'))) {
    throw 'Run Install.ps1 from the built artifacts/module directory.'
}
if (!(Test-Path -LiteralPath $marker) -and
    ((Test-Path -LiteralPath $install) -or (Test-Path -LiteralPath $link) -or (Test-Path -LiteralPath $signIn))) {
    throw 'A module installation path is occupied by unmanaged files.'
}
Assert-MicShortcutOwner $link
Assert-MicShortcutOwner $signIn
$null = New-Item -ItemType Directory -Path $install -Force
$settings | ConvertTo-Json | Set-Content -LiteralPath $marker -Encoding UTF8
foreach ($name in ($owned | Where-Object { $_ -notlike 'settings.json*' })) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $install $name) -Force
}
if (($QuietFeedback -or $PSBoundParameters.ContainsKey('Feedback')) -and (Test-Path -LiteralPath $feedbackFile)) {
    Remove-Item -LiteralPath $feedbackFile
}
if ($PSBoundParameters.ContainsKey('Shortcut') -and (Test-Path -LiteralPath "$marker.hotkeys")) {
    Remove-Item -LiteralPath "$marker.hotkeys"
}

function New-MicShortcut([string]$Path, [string]$Extra) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcutLink = $shell.CreateShortcut($Path)
    $shortcutLink.TargetPath = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $shortcutLink.Arguments = '-NoProfile -WindowStyle Hidden -File "' + $launcher + '" ' + $Extra
    $shortcutLink.WorkingDirectory = $install
    $shortcutLink.IconLocation = (Join-Path $directory 'ShareX.exe') + ',0'
    $shortcutLink.Save()
}

New-MicShortcut $link ''
if ($AtSignIn) { New-MicShortcut $signIn '-SignIn' }
elseif (Test-Path -LiteralPath $signIn -PathType Leaf) { Remove-Item -LiteralPath $signIn }
