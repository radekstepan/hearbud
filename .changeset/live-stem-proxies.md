---
"hearbud": patch
---

Live stem proxies (MP3/Opus) for fast uploads

- What: new `Hearbud/StemProxyEncoder.cs` encodes the mic/system stems
  **while recording**, on the existing background writer thread, so a
  `*-system.mp3` + `*-mic.mp3` (or `.opus`) pair is finished the moment
  Stop is pressed instead of after a post-process pass. WAV masters keep
  being written unchanged — the proxies are additive. Mic is folded to
  mono (voice is mono, upload halves) and the system stem folds to
  stereo; fixed transparent bitrates live in `StemProxyPolicy`
  (MP3 128k sys / 96k mic-mono, Opus 96k sys / 48k mic-mono). Opus uses
  the managed Concentus encoder (new `Concentus` + `Concentus.Oggfile`
  packages; no native DLL ships). New `StemProxies` setting
  (`"off" | "mp3" | "opus"`, **default off**) with a Settings combo box,
  threaded through `RecorderStartOptions.StemProxies`. `EngineStatusEventArgs`
  gains `OutputPathSystemProxy`/`OutputPathMicProxy` so callers can find
  the upload-ready files. Construction is fail-soft: a missing Media
  Foundation MP3 encoder or a bad rate logs once and leaves the WAV path
  untouched. New `StemProxyPolicyTests` cover tag parsing, bitrates,
  channel policy and PCM16 downmix (mono↔stereo, 5.1 fold, guard rails).
- Why: sessions are recorded as WAV (`~11.5 MB/min per stem`), which is
  far too large to upload after the fact. Encoding a ~12x smaller proxy
  in parallel turns a multi-minute upload into one that can start before
  Stop; wall-clock cost is a few percent of one core.
- Verification: **not built locally** — this box has no `dotnet` SDK
  (`dotnet: command not found`), and `Hearbud` targets `net8.0-windows`.
  Gate is the `build-windows` CI job (`dotnet test Hearbud.sln` +
  `dotnet publish -r win-x64`). Encoder APIs (`MediaFoundationEncoder.CreateMP3Encoder`
  stream overload, `OpusCodecFactory.CreateEncoder`, `OpusOggWriteStream`)
  were checked against the exact upstream sources for the pinned package
  versions. One upstream trap was found and avoided: CSCore's path-based
  `CreateMP3Encoder` opens a `FileStream` with `_disposeBaseStream=false`
  and never closes it, so the proxy owns its stream to release the file
  deterministically at Stop.
