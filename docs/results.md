# Deployment validation results

Validation used Windows 11 Pro build 26300, the official ShareX 22.5.0 portable x64 ZIP, a disposable copy of the installed distribution, and the released WinKey Patcher v1.0.0. The verified hostfxr, hostpolicy, and CoreCLR came from .NET runtime commit `297acf930fb0f5c07fd4e51d78e521b4ad2e5d1f`. [ShareX distribution](https://github.com/ShareX/ShareX/releases/tag/v22.5.0) · [WinKey Patcher distribution](https://github.com/lucasvhol/sharex-winkey-patcher/releases/tag/v1.0.0)

## v0.3.0

On the WinKey-patched ShareX 22.5.0 installation, a physical **Win + Alt + K** keypress displayed the ShareX overlay and muted the microphone. Core Audio readback confirmed the change. UI smoke tests on a disposable WinKey-patched copy covered both Tools menus, startup notifications enabled and disabled, the unavailable microphone icon, and independent toggle and startup preferences. The source installer built a portable package, and the packaged installer applied and restored the patch on a disposable WinKey-patched copy.

## Deployment baseline

| Check | Observed result |
| --- | --- |
| Runtime property and dependency resolution | The copied apphost loaded an absolute hook path from runtimeconfig under .NET 11.0.0 with an unrelated working directory. The hook resolved the managed ShareX entry assembly and `Avalonia.Base.dll`. |
| Runtime failure behavior | A relative DLL filename, missing module, or uncaught startup-hook exception aborted the probe host with `0xE0434352`. The runtime invoked a duplicate path twice. The production module recorded exactly one load, readiness, and disposal event with a duplicate registration. |
| Direct launch and controlled restart | The official portable apphost attached and disposed through direct launch. Applying and restoring while the disposable WinKey fixture was running closed ShareX gracefully and restarted the same executable with the original portable and multi-instance flags. The restored host ran without the microphone hook. |
| Independent patch order | Both install orders and both restore orders passed with the released WinKey executable. Reapply preserved the runtime configuration and WinKey backups. The released WinKey binaries matched the already catalogued assembly pair. |
| Integrity and recovery | Passed byte-exact restore, preservation of unrelated hooks and AppContext values, recovery on both sides of runtime replacement, simulated reinstall with stale metadata, and missing-payload recovery. The patcher rejected an unsupported assembly, and an already-registered hook declined to attach while the modified fixture still completed startup. |
| Phase 0 migration | A Windows shortcut fixture verified legacy shortcut, endpoint role, registration route, sound and notification migration, preservation of edited hotkeys and unrelated shortcuts, rollback after a locked shortcut, and safe reapply. |
| Module UI | The host smoke passed Tools → System → Microphone, read-only status, persisted Compact/Detailed/Off feedback, tray status with automatic feedback off, themed overlays, hotkey editing, and registration after closing the editor. |
| Native input and audio | Synthetic activation of a custom registered native chord on the WinKey-patched host changed the endpoint from unmuted to muted and then back. Both roles resolved the same hardware endpoint. Independent Core Audio readback confirmed restoration. |
| Default chord | Windows reported that Win + Alt + K was already registered in this session. A custom native chord and opt-in hook attachment both passed. |

## Measurements

Twenty additional alternating startup pairs used the same warmed portable profile and no concurrent fixture runs. Launch-to-observed-ready samples include the harness polling interval.

| Marker | Stock median / p95 | Patched median / p95 |
| --- | ---: | ---: |
| ShareX startup log | 884 / 897 ms | 879 / 909 ms |
| Process launch to observed readiness | 937 / 959 ms | 959 / 989 ms |
| Hook entry to module readiness | — | 913 / 945 ms |

Eight alternating pairs used the same portable copy, silent launch, disabled toggle feedback, four seconds to settle, and approximately ten seconds of idle sampling per process. Launch-to-observed-readiness median was 973 ms stock and 998 ms patched. The series had a shared-host outlier in the last pair, when both launches took longer and the module launch overlapped another fixture test.

- Idle CPU time ranged from 0.00 to 3.88 seconds stock and 0.00 to 2.78 seconds patched. In five pairs, both processes used less than 0.09 seconds of CPU during the interval.
- Final paired private-memory deltas ranged from −104.77 to +89.36 MiB. Working-set deltas ranged from −45.79 to +35.54 MiB. Handle deltas ranged from −58 to +79 and thread deltas from −3 to +13. The short samples did not establish steady-state memory or resource trends.
- The authorized native activation and restoration measured 19.114 ms and 12.910 ms from hotkey receipt through mute readback. Two samples do not establish a warm latency percentile.

Raw local startup, idle, and host traces are in `artifacts/deployment-paired`, `artifacts/deployment-startup-clean`, and `artifacts/deployment-native-toggle.trace`.

## Release gates still open

- Verify the setup-created Start menu shortcut and actual Windows sign-in launch using a patched setup installation. The native shortcut was inspected and targets the original executable. Direct launch and native silent restart were tested on disposable copies.
- Test a protected installation with real elevation, and repeat upgrade and reinstall with the actual ShareX setup program. The automated recovery fixture simulates replacement of runtimeconfig.
- Test physical key delivery and live calls. Also verify audible sound feedback, distinct communications and multimedia devices, and shared/exclusive capture behavior.
- Run longer idle, typing, and toggle-stress series to establish the memory, handle, and warm-latency gates. Review the CI run before publishing the versioned package.
