<div align="center">
  <img src="assets/logo.png" alt="ShareX Microphone Module logo" width="112" />

  <h1>ShareX Microphone Module</h1>

  <p><strong>Native microphone mute controls for ShareX.</strong></p>
  <p>Toggle your Windows microphone with <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>K</kbd>, without an additional background utility.</p>

  <p>
    <a href="https://github.com/lucasvhol/sharex-mic-module/releases"><img src="https://img.shields.io/github/v/release/lucasvhol/sharex-mic-module?style=flat-square&label=version" alt="Latest release version" /></a>
    <a href="https://github.com/lucasvhol/sharex-mic-module/actions/workflows/windows.yml"><img src="https://img.shields.io/github/actions/workflow/status/lucasvhol/sharex-mic-module/windows.yml?branch=main&style=flat-square&label=build" alt="Windows validation" /></a>
    <img src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?style=flat-square" alt="Windows x64" />
    <img src="https://img.shields.io/badge/ShareX-22.5.0-6478BE?style=flat-square" alt="ShareX 22.5.0" />
    <img src="https://img.shields.io/badge/language-C%23-512BD4?style=flat-square" alt="C sharp" />
    <img src="https://img.shields.io/badge/.NET-11-512BD4?style=flat-square" alt=".NET 11" />
  </p>

  <p>
    <a href="#powershell-recommended">Quick start</a> ·
    <a href="#features">Features</a> ·
    <a href="#configuration">Configuration</a> ·
    <a href="#compatibility">Compatibility</a> ·
    <a href="#building-from-source">Build from source</a>
  </p>
</div>

## Overview

Windows provides a microphone mute shortcut for supported calling applications, but its availability depends on the application and call state.

ShareX Microphone Module integrates microphone control directly into an existing [ShareX](https://github.com/ShareX/ShareX) installation. The default shortcut, <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>K</kbd>, toggles the configured Windows capture endpoint and verifies the resulting mute state through Core Audio.

The module runs inside ShareX itself, without a separate launcher, background process or service. It operates independently of the [ShareX WinKey Patcher](https://github.com/lucasvhol/sharex-winkey-patcher).

## Features

- **Global microphone shortcut** — mute or unmute the configured capture endpoint while ShareX is running.
- **Native ShareX integration** — controls in the main window, tray menu and Hotkey settings.
- **Configurable feedback** — compact, detailed or disabled notifications, optional sound and independent startup notifications.
- **Endpoint selection** — choose the default communications or multimedia capture device.
- **Windows-key fallback** — intercept supported Windows-key shortcuts when native registration fails.
- **In-process operation** — event-driven integration without a separate resident utility or startup polling.
- **Reversible installation** — restore the original runtime configuration while preserving unrelated hooks and microphone preferences.
- **Portable support** — compatible with verified installed and portable ShareX distributions, including WinKey-patched installations.

## Usage

### PowerShell (recommended)

**For most users, PowerShell is all you need.** The installer handles downloading, verifying, applying, updating and restoring the module. No repository clone, manual download or .NET SDK installation is required.

Open PowerShell in Windows Terminal and run the command for your desired operation. Administrator privileges are requested when modifying a protected ShareX installation.

#### Apply or update the patch

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/lucasvhol/sharex-mic-module/main/install.ps1)))
```

After completion, open ShareX normally and press <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>K</kbd> to toggle the microphone.

#### Check patch status

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/lucasvhol/sharex-mic-module/main/install.ps1))) -Check
```

#### Restore the original installation

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/lucasvhol/sharex-mic-module/main/install.ps1))) -Restore
```

#### Open the graphical interface (optional)

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/lucasvhol/sharex-mic-module/main/install.ps1))) -Gui
```

The GUI is optional; PowerShell covers the normal installation and recovery workflow.

> [!NOTE]
> The [installer](install.ps1) downloads the self-contained release package (or the separate executable and manifest used by earlier releases) and verifies the patcher's SHA-256 checksum. When a patch or restore requires ShareX to close, the patcher requests a graceful exit and relaunches any instance it closed.

> [!IMPORTANT]
> The one-line commands execute the current installer source from the main branch. Only run them if you trust the source. The checksum verifies the executable against the release manifest; it does not independently authenticate the installer. For reviewed or reproducible execution, use a trusted local script and release.

<details>
<summary><strong>Advanced PowerShell options</strong></summary>

| Parameter | Description |
| --- | --- |
| `-Check` | Inspect compatibility and patch status without modifying ShareX. |
| `-Restore` | Remove the microphone patch and retain preferences. |
| `-Gui` | Open the graphical patcher. |
| `-ShareXPath <path>` | Select a specific ShareX installation directory. |
| `-Version <tag>` | Download a specific published patcher release, such as `v0.3.0`. |

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/lucasvhol/sharex-mic-module/main/install.ps1))) -ShareXPath 'D:\Apps\ShareX'
```

The `-Check`, `-Restore` and `-Gui` modes are mutually exclusive. Without a mode switch, the installer applies or updates the patch. In check mode, exit code `1` indicates a supported installation that is ready to patch.

</details>

<details>
<summary><strong>Local execution and release packages</strong></summary>

The Windows x64 patcher is available as a standalone EXE or a ZIP.

| Build | EXE | ZIP |
| --- | --- | --- |
| Self-contained, with .NET included | [Download EXE](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-self-contained.exe) | [Download ZIP](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-self-contained.zip) |
| Smaller, requires the [.NET 11 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) | [Download EXE](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-runtime-required.exe) | [Download ZIP](https://github.com/lucasvhol/sharex-mic-module/releases/latest/download/ShareX.MicPatcher-win-x64-runtime-required.zip) |

Run either standalone EXE directly. To use the included PowerShell installer, extract the appropriate ZIP and open PowerShell in that folder.

```powershell
Unblock-File -LiteralPath .\install.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1
```

If your session permits scripts, run `.\install.ps1` directly with the same options. Alternatively, run `ShareX.MicPatcher.exe` to apply the patch, or pass `-Check`, `-Restore`, `-Gui` or `-ShareXPath` as appropriate. Each package contains its own executable, installer and checksum manifest.

</details>

## Configuration

### ShareX integration

| Location | Function |
| --- | --- |
| **Tools → System → Microphone** | Read microphone state and configure notifications. Available in the main window and tray menu. |
| **Tray menu → Microphone status** | Read mute state without changing it, even when automatic feedback is disabled. |
| **Hotkey settings → Toggle microphone status** | Edit or add shortcuts. Changes take effect when the editor closes. |
| **Run ShareX when Windows starts** | Manage sign-in startup through ShareX itself. |

Toggle notifications support **Compact**, **Detailed** and **Off**. **Show startup notification** independently controls the status card displayed on normal startup. ShareX's silent startup remains quiet.

### Advanced preferences

Preferences are stored separately for each installation under `%LOCALAPPDATA%\ShareX\Microphone`. Run `-Check` to locate the corresponding directory.

<details>
<summary><strong>Default settings.json and configuration reference</strong></summary>

Create `settings.json` in the per-installation directory to customize the initial defaults:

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

| Setting | Description |
| --- | --- |
| `Shortcut` | Initial microphone shortcut. |
| `Role` | `Communications` or `Multimedia`, selecting the corresponding default capture endpoint. |
| `Route` | `Native` uses native hotkey registration with a Windows-key hook fallback; `Hook` uses the hook directly. |
| `Sound` | Enable audible feedback. |
| `Feedback` | `Compact`, `Detailed` or `Off`. |
| `StartupNotification` | Show the microphone status card on normal startup. |

Preferences saved through ShareX's hotkey editor and notification picker take precedence over the initial JSON values. Restart ShareX after editing the JSON.

</details>

## Compatibility

| Component | Requirement |
| --- | --- |
| Operating system | Windows x64; validation performed on Windows 11 Pro |
| ShareX | 22.5.0 x64 (verified host and bundled runtime) |
| Distribution | Official installed or portable build |
| WinKey Patcher | v1.0.0 verified; optional |
| Runtime | Self-contained package or .NET 11 Desktop Runtime; ShareX uses its bundled .NET 11 runtime |
| Permissions | Standard user at runtime; elevation when required for file modifications |

> [!NOTE]
> Compatibility depends on the verified ShareX host, runtime and assembly identities. Other ShareX versions are not automatically supported. The shortcut changes the selected Windows capture endpoint, not every microphone or an application-specific mute indicator.

## How it works

The microphone module does not rewrite ShareX's managed assemblies. Instead, it registers an absolute .NET startup-hook path in `ShareX.runtimeconfig.json` and attaches to ShareX's existing readiness and UI lifecycle.

| Component | Responsibility |
| --- | --- |
| `ShareX.MicPatcher.exe` | Discovers and verifies installations, applies or restores the hook, and handles recovery. |
| `ShareX.runtimeconfig.json` | Loads the module through the .NET `STARTUP_HOOKS` property. |
| `ShareXMic.dll` | Integrates microphone controls, notifications, shortcut registration and Core Audio operations. |
| `.sharex-mic/` | Stores installation metadata, verified payloads, original configurations and recovery information. |

The module first attempts native `RegisterHotKey` registration. For conflicting Windows-key shortcuts, it falls back to a low-level keyboard hook. Each activation resolves the configured capture endpoint, reads its mute state, toggles it and verifies the result.

The patcher stages and verifies its payload before modifying runtime configuration. Restoration preserves unrelated changes where possible and remains independent of the WinKey Patcher's assembly backups.

## Updates and recovery

After a ShareX update, run `-Check` and reapply the patch if the new build is supported. Restore before moving a portable installation whenever possible, then apply again at the new path.

| Issue | Recommended action |
| --- | --- |
| Installation not detected | Specify the installation directory with `-ShareXPath`. |
| Shortcut stops working after an update | Check patch status and reapply if supported. |
| Missing hook DLL or ShareX fails to start | Run `-Restore` before retrying. |
| Release executable or checksum unavailable | Follow the source build instructions. |
| Microphone does not affect a particular application | Check that the application uses the selected capture endpoint. |
| Installation or binding error | Inspect the corresponding diagnostic log. |

Diagnostic logs:

- **Patcher:** `%LOCALAPPDATA%\ShareX\Microphone\patcher.log`
- **Module:** `module.log` beside the per-installation preferences.

<details>
<summary><strong>Migration from the legacy Phase 0 launcher</strong></summary>

Applying the patch migrates missing preferences from the matching legacy installation and removes its verified legacy Start menu and startup shortcuts. Use ShareX's own **Run ShareX when Windows starts** setting if sign-in startup was previously managed by the legacy launcher.

</details>

Report reproducible problems through [GitHub Issues](https://github.com/lucasvhol/sharex-mic-module/issues), including Windows, ShareX and patcher versions and relevant diagnostic output.

## Building from source

Requires Windows, PowerShell and the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0).

```powershell
git clone https://github.com/lucasvhol/sharex-mic-module.git
cd sharex-mic-module
.\scripts\Build.ps1
```

The build compiles the module and endpoint probe, runs shortcut and migration tests, and produces both the self-contained and runtime-required Windows x64 packages under `artifacts/release-<version>/`. Each ZIP contains its matching installer and SHA-256 manifest.

<details>
<summary><strong>Install directly from a source checkout or source ZIP</strong></summary>

The local installer builds a package into `artifacts/local/` on its first run and reuses it on subsequent runs.

```powershell
Unblock-File -LiteralPath .\install.ps1, .\scripts\Build.ps1
.\install.ps1 -Check
.\install.ps1
```

If PowerShell blocks script execution, use `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1` after unblocking the trusted scripts. The execution policy applies only to that process.

To rebuild the cached package after editing the source:

```powershell
.\scripts\Build.ps1 -OutputDirectory .\artifacts\local
```

</details>

## Documentation and validation

| Document | Description |
| --- | --- |
| [Architecture](docs/architecture.md) | Runtime integration, deployment and recovery design. |
| [Validation procedure](docs/validation.md) | Reproducible integration and deployment checks. |
| [Validation results](docs/results.md) | Tested configurations, performance observations and remaining validation gates. |

The [Windows validation workflow](https://github.com/lucasvhol/sharex-mic-module/actions/workflows/windows.yml) provides automated checks. Documented integration results include physical default-shortcut activation on a WinKey-patched ShareX host and verified Core Audio readback. Live-call compatibility and longer resource measurements remain separate validation items.

## Contributing

Bug reports and pull requests are welcome. Keep changes focused, document the ShareX version tested and validate application, restoration, shortcut registration and microphone behavior. Do not commit modified ShareX binaries.

## Acknowledgments

- [ShareX](https://github.com/ShareX/ShareX) — the application targeted by this utility.
- [.NET](https://github.com/dotnet/runtime) — the managed runtime and startup-hook mechanism.
- [Avalonia](https://github.com/AvaloniaUI/Avalonia) — the UI framework used by ShareX.

## License

No standalone project license is currently declared in this repository. ShareX and third-party components retain their respective licenses.

This is an independent utility, not an official ShareX project. ShareX names and artwork belong to their respective owners.

---

<div align="center">
  Maintained by <a href="https://github.com/lucasvhol">@lucasvhol</a> · <a href="https://github.com/lucasvhol/sharex-mic-module/issues">Issues</a>
</div>
