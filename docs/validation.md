# Phase 0 validation procedure

Use disposable copies of the official x64 setup and portable distributions. Record the package, SHA-256, Windows build, ShareX assembly metadata, WinKey Patcher version, endpoint hardware, device driver, and active shortcut route. Preserve the raw traces and sample data. A test running with the installed distribution in portable mode tests that profile layout. Repeat it with the official portable asset before claiming distribution coverage.

## Automated and scripted checks

- Run `scripts/Build.ps1` and `tests/Compatibility.Tests.ps1` on Windows. The SDK build is the release-shaped build. `-FrameworkCompiler` uses the inbox compiler for diagnostics when the SDK is absent. That build is independently smoke-tested inside ShareX's bundled .NET runtime.
- Copy each validated layout under `artifacts/`, prepare an isolated profile with the onboarding screen dismissed, and run `tests/HostSmoke.ps1 -ShareXDirectory <fixture> -Trace <new-trace-file>`. Repeat with `-Shortcut Win+Alt+K` and then `-Route Hook`. Inspect the trace for module load, Ready, and disposal. A Ready event proves registration and attachment. It does not measure keyboard delivery.
- Run `tests/UiSmoke.ps1 -ShareXDirectory <fixture> -OutputDirectory <new-directory>` to exercise the actual Tools category, notification preferences, overlay rendering, and the Hotkey settings task picker and capture path. The test uses read-only Core Audio and synthetic states for rendering.
- On disposable stock copies, run both install orders with the reference WinKey Patcher, then remove each product first. After each step launch the remaining product and exercise its shortcut. Compare host hashes and patcher backups with the initial state, including stock after both are removed. Also test a mismatched DLL pair and an unknown release. The launcher must reject module loading and preserve the files.
- Use the probe with `status` and `toggle` on each endpoint role. Verify the result in Windows settings or a separate test client. Use a device reserved for testing when changing mute state. Restore its initial state afterward.

## Windows compatibility matrix

| Area | Scenarios and observations |
| --- | --- |
| Endpoints | Integrated, USB, Bluetooth, and missing or disabled capture defaults. Distinct multimedia and communications defaults. Switch defaults, unplug and reconnect, and change mute externally between activations. |
| Signal path | Compare endpoint readback with independent shared and exclusive clients. Record hardware mute flags and effects on each client. Observe hardware mute buttons and Bluetooth profile transitions separately. |
| Keyboard | Verify single and rapid presses, long holds, repeats, modifier release in either order, and unrelated keys. Count module activations, native Windows call-mute changes, and verified endpoint changes. |
| Apps and shell | Run with Teams, Discord, Zoom, an active browser call, an alternative taskbar, an elevated foreground app, and PowerToys Keyboard Manager with and without a conflicting remap. Compare active and inactive supported calls. |
| Availability boundaries | Record failures in elevated apps, on another desktop or session, when an earlier hook consumes the shortcut, or when Windows reserves the chord. Confirm a configurable alternate shortcut. |
| Install and shutdown | Validate both package types, update and removal, app exit and restart, sign-in behavior, unsupported versions, and a stock instance already running. Verify no module or launcher process remains. |

## Performance

1. Set identical ShareX and Windows settings between paired runs. Use `scripts/MeasurePaired.ps1` for five paired five-minute idle runs. It alternates order and records cumulative CPU, private bytes, working set, thread and handle counts, ShareX startup timestamps, and module readiness traces. Use `-Trials 20 -IdleSeconds 0` for the startup series. Keep package type and other desktop activity constant.
2. For each fresh module launch, enable the opt-in trace and make a single intentional press for the cold measurement. Collect at least 200 further presses per accepted route. Each `toggle` entry measures from the host message to COM readback. Run `scripts/SummarizeTrace.ps1` on the resulting traces. Measure process-launch through verification separately with `Measure-Command` around the probe. Restore the starting mute state at the end of each run.
3. Use `scripts/Measure.ps1` in paired `Typing` runs with the same typing sequence and elapsed time, then in a `ToggleStress` run of at least 1,000 presses. Use WPR/ETW to investigate CPU, keyboard delay, or suspected allocations when available. For hardware-only hook testing use a physical keyboard since the fallback ignores injected events.
4. Require no extra resident process, sustained idle CPU within baseline noise, under 2 MB added steady-state private memory, warm p95 under 50 ms, and stable resource trends. Collect separate runs with normal feedback enabled. Label no-go or untested gates explicitly.
