<p align="center">
  <img src="assets/logo.png" width="112" alt="ShareX logo with a microphone badge" />
</p>

# ShareX Microphone Module

Press **Win + Alt + K** to toggle the default Windows communications microphone from ShareX. ShareX reads back the endpoint state and can show a notification or play a sound. The module supports the verified **ShareX 22.5.0 x64** setup and portable layouts, including **ShareX WinKey Patcher v1.0.0**.

## Install or restore

### From a published release

Choose a Windows x64 ZIP.

| Download | Requirement |
| --- | --- |
| [Self-contained ZIP](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-self-contained.zip) | Includes .NET. |
| [Runtime-required ZIP](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-runtime-required.zip) | Smaller download. Requires the [.NET 11 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/11.0). |

Extract the ZIP and run `ShareX.MicPatcher.exe`, or open PowerShell in the extracted folder and use the installer below. Each ZIP includes `install.ps1` and `SHA256SUMS.txt`. The script verifies the patcher before running it.

```powershell
Unblock-File -LiteralPath .\install.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1
```

Append `-Check` to inspect the installation, `-Restore` to remove the microphone patch, or `-Gui` to open the graphical installer. Use `-ShareXPath 'D:\Apps\ShareX'` to select a portable installation. If your PowerShell session allows scripts, you can run `.\install.ps1` directly with the same arguments.

The patcher executable accepts the same options and requests administrator access when the ShareX directory requires it. When a patch or restore needs to change files, the patcher requests a graceful exit from ShareX and reopens any instance it closed.

After applying, open ShareX through its existing shortcut or `ShareX.exe`. ShareX's own **Run ShareX when Windows starts** setting controls sign-in startup. Restore removes the microphone hook and retains microphone preferences for reinstallation. You can apply or restore the WinKey patch independently.

If you used the Phase 0 launcher, applying the patch copies preferences for the matching installation and removes its verified Start menu and startup shortcuts. Use ShareX's own sign-in setting if you had enabled sign-in through the Phase 0 shortcut.

### From a source checkout or a GitHub source ZIP

Install the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), then open PowerShell in the source folder. If you downloaded and trust the source ZIP, unblock these two scripts. The first installer run builds the patcher into `artifacts\local` and later runs reuse it.

```powershell
Unblock-File -LiteralPath .\install.ps1, .\scripts\Build.ps1
.\install.ps1 -Check
.\install.ps1
```

A check returns exit code 1 when the ShareX installation is supported and the microphone patch is ready to apply. To rebuild after editing the source, run `.\scripts\Build.ps1 -OutputDirectory .\artifacts\local`.

If Windows PowerShell reports that running scripts is disabled, use this command after unblocking the scripts. The execution policy applies to that PowerShell process. Omit `-Check` to apply the patch.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1 -Check
```

## Status, notifications, and shortcuts

- **Tools → System → Microphone** is available in both the main window and the ShareX tray menu. It reads the endpoint state and offers **Compact**, **Detailed**, or **Off** toggle notifications. **Show startup notification** separately controls the microphone status card when ShareX opens normally.
- **ShareX tray menu → Microphone status** checks mute without changing it, including when automatic notifications are off.
- **Hotkey settings → Toggle microphone status** lets you edit or add shortcuts. Changes take effect when the editor closes. If Windows reports that a Windows-key shortcut such as **Win + Alt + K** is already registered, the module intercepts that chord while the binding is active.

The module reads `settings.json` from the per-installation directory shown by `-Check`, under `%LOCALAPPDATA%\ShareX\Microphone`. Create `settings.json` there to set the endpoint role, initial shortcut, route, sound, or startup notification default. The following values are the defaults.

```json
{
  "Shortcut": "Win+Alt+K",
  "Role": "Communications",
  "Route": "Native",
  "Sound": false,
  "Feedback": "Compact",
  "StartupNotification": true
}
```

Choose `Multimedia` to use the Windows default multimedia capture endpoint. The default `Native` route falls back to a low-level keyboard hook for Windows-key registration conflicts. Choose `Hook` to use the keyboard hook for all module shortcuts. The Hotkey settings editor and notification picker save their choices alongside the JSON file and take precedence over its initial values. Restart ShareX after editing the JSON.

## Updates and recovery

After a ShareX update, run `-Check` and reapply when the new build is supported. The patcher verifies the host and its bundled runtime. Use `-Restore` if the hook DLL is missing or if you are moving a portable installation. Restore before moving the folder where possible, then apply at the new path.

The patcher writes `%LOCALAPPDATA%\ShareX\Microphone\patcher.log`. The module records startup and binding errors in `module.log` beside the per-installation preferences.

Build from source with the .NET 11 SDK using `.\scripts\Build.ps1`. The self-contained and runtime-required ZIPs are created under `artifacts\release-0.3.1`.

[Architecture](docs/architecture.md) · [Validation procedure](docs/validation.md) · [Validation results](docs/results.md)
