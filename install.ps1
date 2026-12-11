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
$exe = $null
$temp = $null
$code = 2
try {
    if (!$Version -and $PSScriptRoot) {
        $package = $PSScriptRoot
        $exe = Join-Path $package $name
        $build = Join-Path $PSScriptRoot 'scripts\Build.ps1'
        if (!(Test-Path -LiteralPath $exe -PathType Leaf) -and (Test-Path -LiteralPath $build -PathType Leaf)) {
            $package = Join-Path $PSScriptRoot 'artifacts\local'
            $exe = Join-Path $package $name
            $checksums = Join-Path $package 'SHA256SUMS.txt'
            if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or !(Test-Path -LiteralPath $checksums -PathType Leaf)) {
                & $build -OutputDirectory $package
            }
        }
        $checksums = Join-Path $package 'SHA256SUMS.txt'
    }
    if (!$exe -or !(Test-Path -LiteralPath $exe -PathType Leaf)) {
        $temp = New-Item -Path ([IO.Path]::GetTempPath()) -Name ('ShareXMic-' + [Guid]::NewGuid().ToString('N')) -ItemType Directory
        $exe = Join-Path $temp.FullName $name
        $checksums = Join-Path $temp.FullName 'SHA256SUMS.txt'
        $endpoint = if ($Version) { "download/$Version" } else { 'latest/download' }
        $base = "https://github.com/lucasvhol/sharex-mic-module/releases/$endpoint"
        $archive = Join-Path $temp.FullName 'ShareX.MicPatcher-win-x64-self-contained.zip'
        try {
            $downloadedArchive = $false
            try {
                Invoke-WebRequest -UseBasicParsing -Uri "$base/ShareX.MicPatcher-win-x64-self-contained.zip" -OutFile $archive
                $downloadedArchive = $true
            }
            catch {
                if ([int]$_.Exception.Response.StatusCode -ne 404) { throw }
            }

            if ($downloadedArchive) {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                $zip = [IO.Compression.ZipFile]::OpenRead($archive)
                try {
                    foreach ($file in $exe, $checksums) {
                        $entry = $zip.GetEntry((Split-Path $file -Leaf))
                        if (!$entry) { throw "The release ZIP is missing $(Split-Path $file -Leaf)." }
                        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file, $false)
                    }
                }
                finally { $zip.Dispose() }
            }
            else {
                # Earlier releases provided the patcher and manifest as separate assets.
                Invoke-WebRequest -UseBasicParsing -Uri "$base/SHA256SUMS.txt" -OutFile $checksums
                Invoke-WebRequest -UseBasicParsing -Uri "$base/$name" -OutFile $exe
            }
        }
        catch {
            if ([int]$_.Exception.Response.StatusCode -eq 404) {
                $release = if ($Version) { "Release $Version" } else { 'The latest published release' }
                throw "$release does not provide the patcher and its checksum file. Follow the source build instructions in README.md."
            }
            throw
        }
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
    $PSNativeCommandUseErrorActionPreference = $false
    & $exe @argsForPatcher
    $code = $LASTEXITCODE
}
finally {
    if ($temp) {
        foreach ($file in $exe, $checksums, $archive) {
            if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
        }
        if (!(Get-ChildItem -LiteralPath $temp.FullName -Force)) { Remove-Item -LiteralPath $temp.FullName }
    }
}
exit $code
