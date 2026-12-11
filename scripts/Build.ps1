[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')][string]$Version = '0.3.1',
    [string]$NuGetSource,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts'
$module = Join-Path $out 'module'
$release = if ($OutputDirectory) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory) } else { Join-Path $out "release-$Version" }
$null = New-Item -ItemType Directory -Force -Path $out, $module, $release

& $DotNet build "$root\src\ShareXMic.csproj" -c Release -o $module "-p:Version=$Version"
if ($LASTEXITCODE) { throw 'Module compilation failed.' }
& $DotNet build "$root\tools\EndpointProbe.csproj" -c Release -o "$out\probe"
if ($LASTEXITCODE) { throw 'Probe compilation failed.' }
& $DotNet run --project "$root\tests\ShortcutTests.csproj" -c Release
if ($LASTEXITCODE) { throw 'Shortcut tests failed.' }
& $DotNet run --project "$root\tests\migration\MigrationTests.csproj" -c Release
if ($LASTEXITCODE) { throw 'Migration tests failed.' }

$publish = @('publish', "$root\patcher\ShareX.MicPatcher.csproj", '-c', 'Release',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None',
    "-p:Version=$Version", "-p:ModulePath=$module\ShareXMic.dll")
if ($NuGetSource) { $publish += @('--source', $NuGetSource) }

function New-PatcherPackage([string]$Directory, [string]$Variant, [string]$RuntimeOption) {
    $assetName = "ShareX.MicPatcher-win-x64-$Variant"
    & $DotNet @publish $RuntimeOption -o $Directory
    if ($LASTEXITCODE) { throw "Patcher compilation failed for $Variant." }

    Copy-Item -LiteralPath "$root\install.ps1" -Destination $Directory -Force
    $exe = Join-Path $Directory 'ShareX.MicPatcher.exe'
    $installer = Join-Path $Directory 'install.ps1'
    $checksums = Join-Path $Directory 'SHA256SUMS.txt'
    $hashes = foreach ($file in $exe, $installer) {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $file).Hash, (Split-Path $file -Leaf)
    }
    $hashes | Set-Content -LiteralPath $checksums -Encoding ASCII
    Compress-Archive -LiteralPath $exe, $installer, $checksums -DestinationPath (Join-Path $release "$assetName.zip") -Force
    Copy-Item -LiteralPath $exe -Destination (Join-Path $release "$assetName.exe") -Force
}

New-PatcherPackage $release 'self-contained' '--self-contained'
New-PatcherPackage (Join-Path $release 'runtime-required') 'runtime-required' '--no-self-contained'
