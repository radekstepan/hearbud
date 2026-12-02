---
"hearbud": patch
---

Trim whitespace in persisted MixFormat tags

- What: `MixFormatPolicy.Parse` trims the value before matching, so a
  hand-edited or padded config tag (e.g. `" Opus "`) still maps to Opus
  instead of silently falling back to MP3. Persisted tags are already
  canonicalised by `AppSettings.Validate`.
- Why: CI caught the regression: `MixFormatPolicyTests` asserts padded
  tags parse like the stem-proxy policy, and Parse did not trim.
- Verification: `dotnet build` both projects `-c Release -r win-x64` clean
  (SDK 8.0.100 and SDK 9); the 24-check harness plus the padded-tag case
  pass. CI is the gate for the full suite (Windows-only testhost).
