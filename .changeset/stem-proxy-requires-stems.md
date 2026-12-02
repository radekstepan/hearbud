---
"hearbud": patch
---

Disable stem proxies when WAV stems are off

- What: `SettingsWindow` now greys out the "Live stem proxies" combo while
  "Save separate mic/system stems" is unchecked (`UpdateStemProxyEnabled`,
  re-run on load and on the checkbox's Checked/Unchecked) and swaps the hint
  text to "Requires ‘Save separate mic/system stems’ above." `RecorderEngine.StartAsync`
  also logs `Live stem proxies (…) skipped: stems are disabled.` for the
  stale/hand-edited-config case instead of silently producing nothing.
- Why: proxies are folded from the same PCM blocks as the WAV stems, so the
  old combination (stems off + proxy on) accepted the setting and wrote no
  files at all — no log line, no UI hint.
- Verification: `dotnet build Hearbud/Hearbud.csproj -c Release -r win-x64`
  clean (0 warnings, 0 errors, analyzers + TreatWarningsAsErrors). Built with
  SDK 9 (`global.json` moved aside and restored byte-identical) since only
  9.0.100 is installed here; `Hearbud` targets `net8.0-windows`, so CI's
  `build-windows` job is the gate. WPF UI behavior itself is manual (Windows).
