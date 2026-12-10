# ShareX Microphone Module

Press **Win + Alt + K** to toggle the default Windows communications microphone from ShareX. ShareX reads back the endpoint state and can show a notification or play a sound. The module supports the verified **ShareX 22.5.0 x64** setup and portable layouts, including **ShareX WinKey Patcher v1.0.0**.

## Install or restore

Download and extract the versioned Windows x64 archive. Open PowerShell in the extracted folder and run the command you need. The script verifies the patcher against `SHA256SUMS.txt` before it runs. [Release assets](https://github.com/lucasvhol/sharex-mic-module/releases)

```powershell
.\install.ps1
.\install.ps1 -Check
.\install.ps1 -Restore
.\install.ps1 -Gui
.\install.ps1 -ShareXPath 'D:\Apps\ShareX'
```

You can also run `ShareX.MicPatcher.exe` with the same options. The patcher is portable and includes its own runtime. It requests administrator access when the ShareX directory requires it. When a patch or restore needs to change files, the patcher requests a graceful exit from ShareX and reopens any instance it closed.

After applying, open ShareX through its existing shortcut or `ShareX.exe`. ShareX's own **Run ShareX when Windows starts** setting controls sign-in startup. Restore removes the microphone hook and retains microphone preferences for reinstallation. You can apply or restore the WinKey patch independently.

If you used the Phase 0 launcher, applying the patch copies preferences for the matching installation and removes its verified Start menu and startup shortcuts. Use ShareX's own sign-in setting if you had enabled sign-in through the Phase 0 shortcut.

## Status, notifications, and shortcuts

- **Tools → System → Microphone** reads the endpoint state and offers **Compact**, **Detailed**, or **Off** toggle notifications.
- **ShareX tray menu → Microphone status** checks mute without changing it, including when automatic notifications are off.
- **Hotkey settings → Toggle microphone status** lets you edit or add shortcuts. Changes take effect when the editor closes. Choose an alternate chord when Windows or another app owns **Win + Alt + K**.

The module reads `settings.json` from the per-installation directory shown by `-Check`, under `%LOCALAPPDATA%\ShareX\Microphone`. Create `settings.json` there to change the endpoint role, initial shortcut, route, or sound. The following values are the defaults.

```json
{
  "Shortcut": "Win+Alt+K",
  "Role": "Communications",
  "Route": "Native",
  "Sound": false,
  "Feedback": "Compact"
}
```

Choose `Multimedia` to use the Windows default multimedia capture endpoint. The optional `Hook` route retains the experimental low-level keyboard implementation. The Hotkey settings editor and notification picker save their choices alongside the JSON file and take precedence over its initial values. Restart ShareX after editing the JSON.

## Updates and recovery

After a ShareX update, run `-Check` and reapply when the new build is supported. The patcher verifies the host and its bundled runtime. Use `-Restore` if the hook DLL is missing or if you are moving a portable installation. Restore before moving the folder where possible, then apply at the new path.

The patcher writes `%LOCALAPPDATA%\ShareX\Microphone\patcher.log`. The module records startup and binding errors in `module.log` beside the per-installation preferences.

Build from source with the .NET 11 SDK using `.\scripts\Build.ps1`. The build creates the portable executable, script, versioned ZIP, and SHA-256 manifest under `artifacts\release-0.2.0`.

[Architecture](docs/architecture.md) · [Validation procedure](docs/validation.md) · [Validation results](docs/results.md)
