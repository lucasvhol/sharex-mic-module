[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Path)
$ErrorActionPreference = 'Stop'
$numberFormat = [Globalization.CultureInfo]::InvariantCulture
$startup = @()
$cold = @()
$warm = @()
foreach ($file in $Path) {
    $observations = @(Get-Content -LiteralPath $file)
    $errors = @($observations | Where-Object { $_ -match '^\w+_error,' })
    if ($errors) { Write-Warning "$file contains $($errors.Count) error event(s)." }
    $ready = @($observations | Where-Object { $_ -match '^ready,' })
    $toggles = @($observations | Where-Object { $_ -match '^toggle,' })
    $startup += @($ready | ForEach-Object { [double]::Parse(($_ -split ',', 2)[1], $numberFormat) })
    if ($toggles.Count) {
        $cold += [double]::Parse(($toggles[0] -split ',', 2)[1], $numberFormat)
        $warm += @($toggles | Select-Object -Skip 1 | ForEach-Object {
            [double]::Parse(($_ -split ',', 2)[1], $numberFormat)
        })
    }
}
foreach ($stage in @(@{Name='Ready'; Data=$startup}, @{Name='Cold'; Data=$cold}, @{Name='Warm'; Data=$warm})) {
    $sorted = @($stage.Data | Sort-Object)
    if (!$sorted.Count) { continue }
    [pscustomobject]@{
        Stage = $stage.Name
        Samples = $sorted.Count
        P50ms = $sorted[[int][Math]::Ceiling($sorted.Count * .50) - 1]
        P95ms = $sorted[[int][Math]::Ceiling($sorted.Count * .95) - 1]
    }
}
