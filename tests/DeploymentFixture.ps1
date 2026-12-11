function Get-MicFixture([string]$ShareXDirectory) {
    $root = Split-Path $PSScriptRoot -Parent
    $artifacts = (Resolve-Path -LiteralPath (Join-Path $root 'artifacts')).ProviderPath
    $fixture = (Resolve-Path -LiteralPath $ShareXDirectory).ProviderPath
    if (!$fixture.StartsWith($artifacts + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Use a disposable ShareX copy under artifacts.'
    }
    return $fixture
}

function Get-FixturePreferences([string]$ShareXDirectory) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($ShareXDirectory.ToUpperInvariant()))).Replace('-', '')
    }
    finally { $sha.Dispose() }
    Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) "ShareX\Microphone\$hash"
}

function Set-FixturePreferences([string]$ShareXDirectory, [string]$Shortcut, [string]$Route) {
    $directory = Get-FixturePreferences $ShareXDirectory
    $null = New-Item -Path $directory -ItemType Directory -Force
    @{ Shortcut = $Shortcut; Route = $Route; Feedback = 'Off'; Role = 'Communications'; Sound = $false } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'settings.json') -Encoding UTF8
    $null = New-Item -Path (Join-Path $directory 'trace.enabled') -ItemType File -Force
    foreach ($name in 'trace.csv', 'settings.json.feedback', 'settings.json.hotkeys', 'settings.json.startup') {
        $file = Join-Path $directory $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    return $directory
}

function Get-FixtureStart([string]$ShareXDirectory) {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = Join-Path $ShareXDirectory 'ShareX.exe'
    $start.WorkingDirectory = $env:WINDIR
    $start.Arguments = '-multi -portable -silent -NoHotkeys'
    $start.UseShellExecute = $false
    $start.EnvironmentVariables.Remove('DOTNET_STARTUP_HOOKS')
    return $start
}

function Stop-Fixture([Diagnostics.Process]$Process) {
    $root = Split-Path $PSScriptRoot -Parent
    if (!('HostWindows' -as [type])) { Add-Type -Path (Join-Path $root 'tools\HostWindows.cs') }
    if (!$Process.HasExited) {
        if (![HostWindows]::CloseShareXHost([uint32]$Process.Id)) { $null = $Process.CloseMainWindow() }
        if (!$Process.WaitForExit(5000)) {
            $Process.Kill()
            $Process.WaitForExit()
            throw 'The disposable fixture required forced termination.'
        }
    }
}
