$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'scripts\Compatibility.ps1')
$config = ConvertFrom-Json '{"Shortcut":"Win+Alt+K","Role":"Communications","Route":"Native","Sound":false,"Feedback":true}'
if ((ConvertTo-MicOptions $config) -ne '9,75,2,Native,0,Compact') { throw 'Incorrect legacy default options.' }
$config.Shortcut = 'Shift+Ctrl+F24'
$config.Role = 'Multimedia'
$config.Route = 'Hook'
if ((ConvertTo-MicOptions $config) -ne '6,135,1,Hook,0,Compact') { throw 'Incorrect custom options.' }
$config.Feedback = $false
if ((ConvertTo-MicOptions $config) -ne '6,135,1,Hook,0,Off') { throw 'Legacy quiet setting was lost.' }
$config.Feedback = 'Detailed'
if ((ConvertTo-MicOptions $config) -ne '6,135,1,Hook,0,Detailed') { throw 'Detailed feedback was lost.' }

foreach ($invalid in 'K', 'Win+Win+K', 'Win+F12', 'Win+Unknown', 'Invalid+K') {
    $config.Shortcut = $invalid
    $accepted = $false
    try { $null = ConvertTo-MicOptions $config; $accepted = $true } catch {}
    if ($accepted) { throw "Incorrectly accepted $invalid." }
}
$accepted = $false
try { $null = Get-MicLayout $PSScriptRoot; $accepted = $true } catch {}
if ($accepted) { throw 'Incorrectly accepted an unknown ShareX layout.' }
'Configuration and unknown-layout tests passed.'
