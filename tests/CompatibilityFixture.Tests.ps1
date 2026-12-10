[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$StockDirectory,
    [Parameter(Mandatory)][string]$PatchedDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$scripts = Join-Path $root 'scripts'
. (Join-Path $scripts 'Compatibility.ps1')
$catalog = Get-Content -LiteralPath (Join-Path $scripts 'compatibility.json') -Raw | ConvertFrom-Json
$artifacts = (Resolve-Path -LiteralPath (Join-Path $root 'artifacts')).ProviderPath
$copy = Join-Path $artifacts ('layout-test-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -Path $copy -ItemType Directory
$names = @($catalog.common.PSObject.Properties.Name) + @('ShareX.dll', 'ShareX.HelpersLib.dll')

function Copy-LayoutFile([string]$Source, [string]$Name) {
    Copy-Item -LiteralPath (Join-Path $Source $Name) -Destination (Join-Path $copy $Name) -Force
}

function Assert-UnknownLayout {
    $accepted = $false
    try { $null = Get-MicLayout $copy; $accepted = $true } catch {}
    if ($accepted) { throw 'A mixed stock/patched layout was accepted.' }
}

try {
    foreach ($name in $names) { Copy-LayoutFile $StockDirectory $name }
    if ((Get-MicLayout $copy) -ne 'stock') { throw 'Stock layout did not match.' }
    Copy-LayoutFile $PatchedDirectory 'ShareX.dll'
    Assert-UnknownLayout
    Copy-LayoutFile $PatchedDirectory 'ShareX.HelpersLib.dll'
    if ((Get-MicLayout $copy) -ne 'observed-winkey-patch') { throw 'Patched layout did not match.' }
    Copy-LayoutFile $StockDirectory 'ShareX.dll'
    Assert-UnknownLayout
    Copy-LayoutFile $StockDirectory 'ShareX.HelpersLib.dll'
    if ((Get-MicLayout $copy) -ne 'stock') { throw 'Restored stock layout did not match.' }
    'Stock, patched, mixed and restored layout tests passed.'
}
finally {
    foreach ($name in $names) {
        $file = Join-Path $copy $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    Remove-Item -LiteralPath $copy
}
