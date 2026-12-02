---
"hearbud": patch
---

Opus mix export with fixed speech quality; high-gain hint below the slider

- What: the combined mix can now be saved as Opus as well as MP3.
  Settings → Output Format is a single picker (`WAV master` / `WAV + MP3` /
  `WAV + Opus`) and the bitrate presets are gone; `MixFormatPolicy` fixes
  speech-appropriate quality behind the scenes (MP3 128k, Opus 96k stereo),
  mirroring the existing stem-proxy policy. Persisted state moves from
  `Mp3BitrateKbps` (0 = WAV, >0 = MP3) to `MixFormat`
  (`"wav" | "mp3" | "opus"`); `Validate` migrates old configs and nulls both
  legacy fields on save. New `EncodedMixEncoder` post-processes
  `<base>-mix.wav` into `<base>.mp3`/`<base>.opus`, converting 32-bit mixes
  to 16-bit and folding >2 channels to stereo via `StemProxyPolicy`
  `DownmixPcm16`, reusing the stem encoders (Media Foundation MP3, managed
  Concentus Opus). `EngineStatusEventArgs.OutputPathMp3` becomes
  `OutputPathMixEncoded`, and the session manifest key is `mixEncoded`.
  The mic-gain warning no longer appends "— high, move mic closer" to the
  fixed-width dB label (clipped at the right); above 2× it shows an inline
  banner under the slider in the same style as the USB layout warning.
- Why: speech sessions want a small, upload-ready file without a bitrate
  decision; Opus is ~25% smaller than MP3 at equal quality and needs no
  native DLL. The old hint was unreadable because the 130px label column
  clipped it.
- Verification: `dotnet build Hearbud/Hearbud.csproj -c Release -r win-x64`
  and `dotnet build Hearbud.Tests/Hearbud.Tests.csproj -c Release -r win-x64`
  clean (0 warnings, 0 errors; analyzers + TreatWarningsAsErrors). Built with
  the installed SDK 9 (`global.json` moved aside and restored byte-identical)
  since the box has no 8.0.100; CI's `build-windows` job is the gate, and
  `dotnet test` cannot run here (testhost needs the Windows-only
  Microsoft.WindowsDesktop.App). A 24-check harness against the shipped
  source (`MixFormatPolicy` + `EncodedMixEncoder`) passed: Opus encode of
  44.1 kHz stereo, 48 kHz mono, 32-bit stereo and 5.1→stereo sources produced
  `OggS` files that decode at 48 kHz, progress reached 100, WAV mode is a
  no-op and a missing source fails soft with the exception attached. Media
  Foundation MP3 and the WPF UI remain manual (Windows).
