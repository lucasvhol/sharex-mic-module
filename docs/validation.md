# Windows validation

Use disposable ShareX copies under `artifacts`. Record the official distribution SHA-256, Windows build, ShareX layout, WinKey Patcher release, active route, and capture device. Dismiss first-run onboarding before timed runs.

## Automated checks

- Run `scripts/Build.ps1` to compile, test the shortcut state machine and Phase 0 migration, and package both the self-contained and runtime-required executables.
- Run `tests/Compatibility.Tests.ps1` for the Phase 0 configuration rules. Run `tests/Patcher.Tests.ps1 -StockDirectory <copy> -Patcher <mic-exe> -WinKeyPatcher <winkey-exe>` with the official 22.5.0 portable and WinKey v1.0.0 assets. It verifies both install and restore orders, reapplication, exact and surgical restore, interrupted transactions, reinstall with stale state, missing payload, and unsupported assemblies.
- Apply the portable patcher to a disposable fixture and run `tests/HostSmoke.ps1 -ShareXDirectory <copy> -Trace <new-file>`. Repeat with `-Route Hook` and, when available, with `-Shortcut Win+Alt+K`. The test launches the apphost directly and asserts one load, attach, and disposal event.
- Run `tests/UiSmoke.ps1 -ShareXDirectory <copy> -OutputDirectory <new-directory>`. The UI observer covers the Tools and tray actions, notification preferences, themed overlays, and hotkey editing. The observer uses the patched production module.
- After an apply with ShareX running, verify that the patcher restarts that installation without replaying actions. Exercise the actual setup-created Start menu shortcut and ShareX's native sign-in in a disposable Windows profile. Repeat after restore and after a ShareX upgrade.

## Endpoint and shortcut matrix

| Area | Coverage to record |
| --- | --- |
| Core Audio | Communications and multimedia defaults, distinct default devices, missing or disconnected devices, hardware mute and Bluetooth profile changes |
| Input | Physical Win + Alt + K, a custom chord, repeats, rapid presses, modifier release order, and shortcut conflict reporting |
| Apps | Active and inactive calls in Teams, Discord, Zoom, and supported browsers. Record changes to Windows call mute and the ShareX endpoint separately. |
| Coexistence | WinKey bindings, PowerToys Keyboard Manager remaps, elevated foreground windows, and configurable alternatives |
| Feedback | Compact and detailed overlays, native themes, notification-off state, action-completed sound, and tray and Tools status |

Use a test endpoint or obtain authorization to change the current endpoint. Use the endpoint probe to verify both roles and restore the starting state. Hardware-key delivery and live-call behavior require an interactive keyboard and call session. Synthetic key activation exercises only the native registration route.

## Measurements

Run `scripts/MeasurePaired.ps1 -ShareXDirectory <unpatched-copy> -Patcher <mic-exe> -OutputDirectory <new-directory>`. It alternates stock and patched launches of the same apphost, captures ShareX startup and launch-to-observed-readiness times, and samples CPU, private bytes, working set, handles, and threads. Use at least five five-minute idle pairs for steady-state conclusions. Use `-Trials 20 -IdleSeconds 0` for startup. Keep settings, device, and other desktop activity fixed.

Enable tracing by creating `trace.enabled` next to the module preferences. The next ShareX process writes hook readiness and hotkey-to-readback times to `trace.csv`. Use `scripts/SummarizeTrace.ps1` on cold and repeated warm activations. Remove the marker after diagnostics. Repeat with feedback enabled and collect typing, toggle stress, and longer idle traces before drawing resource or latency conclusions.
