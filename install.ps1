[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Restore,
    [switch]$Gui,
    [string]$ShareXPath,
    [ValidatePattern('^v\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')][string]$Version
)
$ErrorActionPreference = 'Stop'
if (([int]$Check.IsPresent + [int]$Restore.IsPresent + [int]$Gui.IsPresent) -gt 1) { throw 'Choose one of -Check, -Restore, or -Gui.' }
$name = 'ShareX.MicPatcher.exe'
$exe = if ($PSScriptRoot) { Join-Path $PSScriptRoot $name }
$temp = $null
$code = 2
try {
    if (!$Version -and $exe -and (Test-Path -LiteralPath $exe -PathType Leaf)) {
        $checksums = Join-Path $PSScriptRoot 'SHA256SUMS.txt'
    }
    else {
        $temp = New-Item -Path ([IO.Path]::GetTempPath()) -Name ('ShareXMic-' + [Guid]::NewGuid().ToString('N')) -ItemType Directory
        $exe = Join-Path $temp.FullName $name
        $checksums = Join-Path $temp.FullName 'SHA256SUMS.txt'
        $endpoint = if ($Version) { "download/$Version" } else { 'latest/download' }
        $base = "https://github.com/lucasvhol/sharex-mic-module/releases/$endpoint"
        Invoke-WebRequest -UseBasicParsing -Uri "$base/SHA256SUMS.txt" -OutFile $checksums
        Invoke-WebRequest -UseBasicParsing -Uri "$base/$name" -OutFile $exe
    }
    $expected = @(Get-Content -LiteralPath $checksums | Where-Object { $_ -match '^[0-9A-Fa-f]{64}  ShareX\.MicPatcher\.exe$' })
    if ($expected.Count -ne 1 -or (Get-FileHash -LiteralPath $exe).Hash -ne $expected[0].Substring(0, 64)) {
        throw 'ShareX.MicPatcher.exe failed SHA-256 verification.'
    }
    $argsForPatcher = @()
    if ($Check) { $argsForPatcher += '-Check' }
    if ($Restore) { $argsForPatcher += '-Restore' }
    if ($Gui) { $argsForPatcher += '-Gui' }
    if ($ShareXPath) { $argsForPatcher += @('-ShareXPath', $ShareXPath) }
    & $exe @argsForPatcher
    $code = $LASTEXITCODE
}
finally {
    if ($temp) {
        foreach ($file in $exe, $checksums) {
            if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
        }
        if (!(Get-ChildItem -LiteralPath $temp.FullName -Force)) { Remove-Item -LiteralPath $temp.FullName }
    }
}
exit $code
