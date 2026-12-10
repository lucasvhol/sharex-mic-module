function Get-MicFileHash([string]$Path) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { return [BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    }
    finally { $hash.Dispose() }
}

function Get-MicLayout([string]$ShareXDirectory) {
    $catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'compatibility.json') -Raw | ConvertFrom-Json
    foreach ($file in $catalog.common.PSObject.Properties) {
        if ((Get-MicFileHash (Join-Path $ShareXDirectory $file.Name)) -ne $file.Value) {
            throw "Unsupported ShareX file: $($file.Name). Expected ShareX $($catalog.release) x64."
        }
    }
    $app = Get-MicFileHash (Join-Path $ShareXDirectory 'ShareX.dll')
    $helpers = Get-MicFileHash (Join-Path $ShareXDirectory 'ShareX.HelpersLib.dll')
    foreach ($layout in $catalog.layouts) {
        if ($layout.'ShareX.dll' -eq $app -and $layout.'ShareX.HelpersLib.dll' -eq $helpers) {
            return $layout.name
        }
    }
    throw 'Unknown ShareX assembly pair. Install a supported stock release or a verified WinKey-patched layout.'
}

function ConvertTo-MicOptions($Settings) {
    $modifiers = @{ Alt = 1; Ctrl = 2; Shift = 4; Win = 8 }
    $parts = $Settings.Shortcut -split '\+'
    $mask = 0
    if ($parts.Count -lt 2) { throw 'Enter at least one modifier and a key, for example Win+Alt+K.' }
    foreach ($part in $parts[0..($parts.Count - 2)]) {
        $modifier = $part.Trim()
        if (!$modifiers.ContainsKey($modifier) -or ($mask -band $modifiers[$modifier])) {
            throw "Invalid or duplicate shortcut modifier: $modifier"
        }
        $mask = $mask -bor $modifiers[$modifier]
    }
    $key = $parts[-1].Trim().ToUpperInvariant()
    if ($key -cmatch '^[A-Z0-9]$') { $code = [int][char]$key }
    elseif ($key -cmatch '^F([1-9]|1[01]|1[3-9]|2[0-4])$') { $code = 111 + [int]$key.Substring(1) }
    else { throw 'Choose a letter, number or function key (F12 is reserved).' }
    $role = switch ($Settings.Role) {
        Communications { 2 }
        Multimedia { 1 }
        default { throw 'Choose Communications or Multimedia.' }
    }
    $route = switch ($Settings.Route) {
        Native { 'Native' }
        Hook { 'Hook' }
        default { throw 'Choose Native or Hook.' }
    }
    if ($Settings.Sound -isnot [bool]) { throw 'Sound must be a boolean.' }
    $feedback = ConvertTo-MicFeedback $Settings.Feedback
    return "$mask,$code,$role,$route,$([int]$Settings.Sound),$feedback"
}

function ConvertTo-MicFeedback($Value) {
    if ($Value -is [bool]) {
        if ($Value) { return 'Compact' }
        return 'Off'
    }
    switch ($Value) {
        Compact { return 'Compact' }
        Detailed { return 'Detailed' }
        Off { return 'Off' }
        default { throw 'Choose Compact, Detailed or Off for feedback.' }
    }
}
