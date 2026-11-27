---
"hearbud": patch
---

Favorite mic and output devices

- What: `Hearbud/AppSettings.cs` gains `FavoriteMicName` / `FavoriteSpeakerName` (persisted, normalized to `""`). `Hearbud/DeviceChoice.cs` (new) backs the device dropdown rows. `Hearbud/MainWindow.xaml` adds a star button right-aligned on each device label row plus a `★ ` marker in each dropdown item template; `Hearbud/MainWindow.xaml.cs` wires star toggle handlers (click again to clear, saved immediately), repaints header stars + dropdown markers, and auto-selects a present favorite on startup/refresh ahead of the OS-default and last-used fallbacks. All selection readers moved to the `DeviceChoice` helper; `Hearbud.Tests/AppSettingsTests.cs` covers round-trip/clear/defaults/whitespace.
- Why: one-click pinning of preferred mic and output (kept separate) so restarts and device refreshes land on the known-good source.
- Verification: no local .NET SDK on this machine, so not built here; CI build + test run is the gate.
