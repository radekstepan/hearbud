---
"hearbud": patch
---

Drop partial mix encodes on failure

- What: `EncodedMixEncoder.TryEncode` now removes the output file when the
  encode throws or is cancelled. Cleanup runs in `finally` after the encoder
  is disposed (the encoder owns the file stream, so deleting first would
  fail on Windows).
- Why: a failed or cancelled encode left a truncated `.mp3`/`.opus` beside
  the WAV master. Nothing playable, and it looked like a successful export.
- Verification: builds clean (SDK 8.0.100, analyzers + TreatWarningsAsErrors);
  harness passes cancellation (throws, no partial file) and soft failure
  paths; new `EncodedMixEncoderTests.CancelledEncode_LeavesNoPartialFile`.
