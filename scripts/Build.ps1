[CmdletBinding()]
param([switch]$FrameworkCompiler)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts'
$package = Join-Path $out 'module'
$null = New-Item -ItemType Directory -Force -Path $out, $package

if ($FrameworkCompiler) {
    # Diagnostic build for machines with the inbox Framework compiler and no SDK.
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $source = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
    & $csc /nologo /optimize+ /platform:x64 /target:library "/out:$package\ShareXMic.dll" /reference:System.Windows.Forms.dll $source
    if ($LASTEXITCODE) { throw 'Module compilation failed.' }
    & $csc /nologo /optimize+ /platform:x64 "/out:$out\EndpointProbe.exe" "$root\src\Endpoint.cs" "$root\tools\EndpointProbe.cs"
    if ($LASTEXITCODE) { throw 'Probe compilation failed.' }
    & $csc /nologo /optimize+ /platform:x64 "/out:$out\ShortcutTests.exe" /reference:System.Windows.Forms.dll "$root\src\Hotkey.cs" "$root\tests\ShortcutTests.cs"
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
    & "$out\ShortcutTests.exe"
    if ($LASTEXITCODE) { throw 'Shortcut tests failed.' }
}
else {
    & dotnet build "$root\src\ShareXMic.csproj" -c Release -o $package
    if ($LASTEXITCODE) { throw 'Module compilation failed.' }
    & dotnet build "$root\tools\EndpointProbe.csproj" -c Release -o "$out\probe"
    if ($LASTEXITCODE) { throw 'Probe compilation failed.' }
    & dotnet run --project "$root\tests\ShortcutTests.csproj" -c Release
    if ($LASTEXITCODE) { throw 'Shortcut tests failed.' }
}

foreach ($name in 'Launch.ps1', 'Compatibility.ps1', 'compatibility.json', 'Install.ps1') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $package -Force
}
