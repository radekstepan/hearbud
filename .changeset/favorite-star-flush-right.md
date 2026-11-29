---
"hearbud": patch
---

Favorite star: flush-right glyph, auto-restore muted checkbox

- What: `Hearbud/MainWindow.xaml` switches each label row back to a stretching `Grid` (`*` + `Auto` columns) with the star in a fixed-width (24) zero-padding button, `HorizontalAlignment="Right"` — the glyph itself now sits flush with the dropdown's right edge instead of floating in padded button space. `Hearbud/MainWindow.xaml.cs` fixes a checkbox latch: an automatic uncheck while a side has no devices sets a `_micAutoOff`/`_spkAutoOff` flag (explicit user mutes set none), the flag re-checks the box when devices return and persists as on at close, so a source that was on comes back on.
- Why: right-edge alignment must be measured at the glyph, not the button; and a source with 1 device should auto-enable rather than stay latched off from an earlier empty-side state.
- Verification: no local .NET SDK on this machine, so not built here; CI build + test run is the gate.
