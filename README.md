# SLIPI CONTROL (Rust migration checkpoint)

SLIPI CONTROL is moving to a Rust and Tauri application. The current target has six primary tabs: Home, Games, Crosshair, Clips, Personalization and Settings. The visible app is branded SLIPI CONTROL; Norbanner's existing settings and Rust system modules power the Personalization tab.

This is a migration checkpoint, not a feature-complete replacement. Home telemetry and Norbanner personalization are wired. Game management, crosshair overlay/editor and clip recording/library are still retained as source under `legacy/SLIPI_CONTROL` and are not connected to the new UI yet. Their code and existing user data must be retained until each Rust/compatibility implementation is validated.

See [MIGRATION_AUDIT.md](MIGRATION_AUDIT.md) for subsystem dependencies and exact status. See [MIGRATION_STATUS.md](MIGRATION_STATUS.md) for prerequisites and build steps.

## Build

On Windows with the pinned Rust toolchain, Node.js, pnpm and WebView2 installed:

```powershell
.\scripts\build-slipi.ps1
```

The current build produces `slipi-control.exe` plus `norbanner.exe`; the latter runs the existing Norbanner desktop engine. The Tauri window is the single SLIPI CONTROL interface, while that companion remains necessary for the system desktop shell.

Norbanner-derived source is distributed under its included MIT license. Its copyright and license notices are retained.
