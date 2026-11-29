---
"hearbud": patch
---

Favorite star polish: alignment, visibility, cursor, color

- What: `Hearbud/MainWindow.xaml` docks each star button right (`DockPanel.Dock="Right"`, declared first so it pins to the edge) and sets `Cursor="Hand"`; `Hearbud/MainWindow.xaml.cs` hides a side's star in `ApplySideAvailability` when that side has zero devices (restored when devices appear) and resolves the starred color via `Application.TryFindResource("AccentBrush")` with a hardcoded #FFEA7D24 fallback so a missing resource can never leave it colorless.
- Why: the star must sit at the far right of the label row, offer no dead control when a source has no options, signal clickability on hover, and always render the accent color when starred.
- Verification: no local .NET SDK on this machine, so not built here; CI build + test run is the gate.
