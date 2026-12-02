---
"hearbud": patch
---

Doc touch-ups for the Opus mix export

- What: `docs/WORKING_WITH_AUDIO.md` now says the 32-bit mix preserves
  headroom before MP3/Opus encoding, the README testing link mentions both
  formats, and the unused `x:Name` on the mic-gain warning text is dropped.
- Why: the container became a choice, so the MP3-only wording was stale.
- Verification: no behavior change; `dotnet build` both projects clean.
