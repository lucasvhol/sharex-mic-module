# ShareX Microphone Module

Phase 0 prototype for ShareX 22.5.0 x64. Press **Win + Alt + K** to toggle the Windows default communications microphone. Choose a different shortcut or the default multimedia capture endpoint in the module settings. ShareX reports the endpoint state after reading it back.

The module runs inside the ShareX process when started from the **ShareX Microphone** shortcut. It uses Windows Core Audio and the runtime bundled with ShareX. Installation is per user. The module leaves the ShareX application files, profile, and WinKey Patcher backups intact.

When feedback is enabled, an interactive launch shows a brief **Shortcut ready** confirmation after registration. The sign-in shortcut starts quietly.

## Status, notifications, and shortcut

- **Tools → System → Microphone** shows the selected endpoint's mute state. Open it or click **Refresh status** to read Windows again. Choose **Compact**, **Detailed**, or **Off** under **Toggle notification**. The setting applies immediately and survives restart.
- **ShareX tray menu → Microphone status** reads the same endpoint and shows its state in the corner. Checking status leaves mute untouched and works when automatic notifications are off.
- **Hotkey settings → Toggle microphone status** lets you capture another shortcut. The initial row shows your current module shortcut. To add another row, choose **Add**, select **Toggle microphone status** from the task picker, then set the hotkey. The module applies the changes when the editor closes. Module rows and shortcut preferences live with the module, and ShareX's saved workflow file contains its ordinary tasks.

Compact shows the ShareX microphone or microphone-off glyph. Detailed adds the verified mute state and device role. Off keeps error alerts. The optional sound setting is independent.

## Build and try it

From Windows PowerShell or PowerShell 7, with the .NET 11 SDK available:

```powershell
./scripts/Build.ps1
./tests/Compatibility.Tests.ps1
./artifacts/probe/EndpointProbe.exe status communications
```

Close ShareX and install from the built package. Then launch **ShareX Microphone** from the Start menu.

```powershell
./artifacts/module/Install.ps1 -ShareXDirectory 'C:\Program Files\ShareX'
```

Installer options include `-Shortcut 'Ctrl+Shift+F11'`, `-Role Multimedia`, `-Feedback Detailed`, `-Sound`, and `-AtSignIn`. `-QuietFeedback` is equivalent to `-Feedback Off`. Passing `-Shortcut` replaces the module's edited shortcut list. If you use the module sign-in shortcut, turn off ShareX's own sign-in setting to avoid a launch race. Run `Install.ps1 -Remove` from the package with ShareX closed to remove the module.

The default route uses native Windows registration. The optional `-Route Hook` is an experimental alternative for compatibility testing. Its behavior with live calls, system-owned hotkeys, and other keyboard interception tools needs validation before release. The allowlist admits the observed stock and WinKey-patched assembly pairs only. When ShareX updates, use the launcher in stock mode or start ShareX directly until the new assembly set has been verified.

See the [architecture](docs/architecture.md), [validation procedure](docs/validation.md), and [measured results](docs/results.md).
