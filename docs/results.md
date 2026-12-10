# Phase 0 results

Measured on Windows 11 build 26200.9974 in a standard-user session with disposable x64 ShareX 22.5.0 copies. The stock fixture used the original assembly pair from the installed copy's backups. The patched fixture used the observed installed WinKey assembly pair. Both used isolated portable-mode profiles. The local build used the Windows Framework C# compiler because the session had runtimes and no .NET SDK. The module loaded in the ShareX apphost's bundled .NET 11.0.0 runtime.

## Verified

| Check | Result |
| --- | --- |
| Build, shortcut state, configuration | Passed diagnostic compilation and automated checks for held and repeated keys, unrelated input, modifier order, configuration parsing, and rejection of unknown layouts. |
| Compatibility classification | Recognized stock and observed WinKey-patched pairs. Rejected both mixed pairs. Recognized the restored stock pair. |
| Host attachment and shutdown | Stock accepted native Win + Alt + K. The observed patched layout accepted native Win + Alt + K and the opt-in low-level hook in separate runs. A custom native chord also attached. The closing traces confirmed disposal on the UI thread. Registration was tested with no intentional hotkey delivery. |
| Core Audio discovery | Both default roles resolved to the same capture endpoint. It reported unmuted and hardware flags `0x7`. Read-only fresh-process measurements for COM activation and state read ranged from 20.5 to 27.2 ms, excluding process launch. |

## Performance

| Startup marker | Samples | p50 | p95 |
| --- | ---: | ---: | ---: |
| Stock ShareX startup marker | 20 | 1,352 ms | 1,848 ms |
| Module-loaded ShareX startup marker | 20 | 1,340 ms | 1,831 ms |
| Module hook entry through hotkey readiness | 20 | 1,361 ms | 1,851 ms |

The paired startup series measured fresh ShareX processes on an already warmed host and profile. It used a custom native chord and had feedback disabled. The module marker excludes launcher process startup and hash validation.

Three exploratory paired idle trials measured roughly 10 seconds after a 3-second settling period. CPU time was 1.33–2.03 s for stock and 1.38–1.42 s with the module. Final paired private-memory deltas were +5.32, −13.27, and +24.40 MiB. Final paired working-set deltas were +7.80, −12.19, and +24.74 MiB. Handle deltas were +3, +8, and +9, and thread deltas were 0, +1, and +1. These short samples do not establish the idle, memory, or leak gates. The launcher had already exited during sampling. The module was running within ShareX.

## Assembly metadata

All listed managed assemblies reported version `22.5.0.0`.

| Assembly | MVID | Managed native header |
| --- | --- | --- |
| `ShareX.dll` | `0af9143b-11c9-47c4-9d35-5d7862551f50` | Present in stock and absent in the observed patch |
| `ShareX.HelpersLib.dll` | `a7dd8e4f-4eed-47f0-b5b6-6bb45c0f91e5` | Present in stock and absent in the observed patch |
| `ShareX.Avalonia.dll` | `20cc88cd-0b93-4b2d-8406-a9f388365b89` | Present |
| `ShareX.ScreenRecordingLib.dll` | `13f554b2-8508-4867-b8b5-b528ec4085dd` | Present |

The WinKey rewrite preserved both MVIDs. The launcher uses full file hashes to tell the layouts apart.

## Release gates still open

- A dedicated capture test endpoint is needed for write and readback validation, cold and warm toggle latency, repeated toggles, disconnect and reconnect, and shared versus exclusive capture. This session kept the active microphone state intact.
- The physical-key and live-call matrix is pending, including detection of the Windows call action alongside the module. Native registration alone establishes neither delivery nor exclusivity.
- The official portable ZIP, released WinKey Patcher executable, both real installer/uninstaller orderings, sign-in integration, and the SDK CI build still need validation. Network access from the shell could not retrieve external release assets. The observed WinKey pair is the only patched layout in the allowlist.
- Full-length idle runs, continuous typing, toggle stress, and module network/file activity tracing remain pending. Phase 0 establishes startup-hook viability for the tested layouts. Production acceptance remains open.

## UI update

The Windows UI fixture exercises **Tools → System → Microphone**, status reads, repeated changes to the notification preference, the ShareX tray action with automatic notifications off, and **Toggle microphone status** in the native hotkey editor. It verifies that a changed shortcut is saved and actually registered after closing the editor. Compact and detailed overlays were rendered with synthetic mute states and inspected in ShareX's dark and light themes. The test host exposed one monitor. The earlier startup and idle numbers predate the UI update.
