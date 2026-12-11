[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')][string]$Version = '0.3.0',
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

$publish = @('publish', "$root\patcher\ShareX.MicPatcher.csproj", '-c', 'Release', '--self-contained',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None',
    "-p:Version=$Version", "-p:ModulePath=$module\ShareXMic.dll", '-o', $release)
if ($NuGetSource) { $publish += @('--source', $NuGetSource) }
& $DotNet @publish
if ($LASTEXITCODE) { throw 'Portable patcher compilation failed.' }

Copy-Item -LiteralPath "$root\install.ps1" -Destination $release -Force
$names = @('ShareX.MicPatcher.exe', 'install.ps1')
$hashes = @($names | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $release $_)).Hash, $_ })
$checksums = Join-Path $release 'SHA256SUMS.txt'
$hashes | Set-Content -LiteralPath $checksums -Encoding ASCII
$zip = "ShareX.MicPatcher-v$Version-win-x64.zip"
Compress-Archive -LiteralPath @((Join-Path $release $names[0]), (Join-Path $release $names[1]), $checksums) -DestinationPath (Join-Path $release $zip) -Force
'{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $release $zip)).Hash, $zip |
    Add-Content -LiteralPath $checksums -Encoding ASCII
