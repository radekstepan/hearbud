# Hearbud

Record your PC’s **system audio (WASAPI loopback)** and your **microphone** at the same time, with live meters, adjustable gains, and one-click export to **MP3 or Opus**. Built for meetings, streams, and quick captures - inspired by the classic “earbud taped to the mic” hack, but without the tape. 😉

![App screenshot](screenshot.png)

## Highlights

- **Loopback + Mic** captured in sync  
  - Writes three parallel WAVs during capture:
    - `*-system.wav` (raw system/loopback)
    - `*-mic.wav` (raw microphone, auto-converted to match loopback format)
    - `*-mix.wav` (system + mic sum, normalized only on overs so in-range audio stays bit-transparent)
  - After stop, the mix is encoded to `*.mp3` or `*.opus` (Settings → Output Format).
    Quality is speech-tuned and fixed (MP3 128k / Opus 96k), so there are no bitrate presets.

- **Quality-focused pipeline**
  - Mix WAV is **32-bit PCM** (configurable) to avoid an extra 16-bit quantization step before encoding.
  - **Soft clipping** (tanh) on the mix prevents harsh distortion if gains are pushed.
  - **TPDF dither** applied when writing 16-bit PCM (mic/system WAVs) to reduce low-level crunch.
  - **Live stem proxies** (optional): encode `*-system` + `*-mic` to MP3 or Opus *while recording*,
    so an upload-sized pair is ready the moment you stop. Mic is folded to mono; bitrates are
    fixed and transparent. WAV masters are still written.

- **Smart alignment**
  - Loopback is the **clock source**. Mic is buffered in a ring and pulled to match loopback chunks.
  - If loopback goes silent (e.g., mic-only speaking), files still roll: system = zeros, mix = mic-only.
  - When loopback resumes, stale mic backlog is **dropped**, so you don’t hear old mic over new system.

- **Live meters & gains**
  - Smooth, throttled (10 Hz) UI level updates with **RMS + Peak** and clip flashes.
  - Independent **Mic** and **System** gains affect both meters and mix balance.

- **Ergonomics**
  - **Settings dialog** for output format (WAV / WAV + MP3 / WAV + Opus), stems, auto-stop limits, countdown, and remappable hotkeys.
  - Non-clobbering filenames (`foo (1).wav`, `foo (2).mp3`, etc.).
  - Session log (`*.txt`) written next to outputs; per-second diagnostics include FIFO under/overruns and mic backlog (latency) snapshots.
  - **Ctrl+R** to start, **Ctrl+P** to pause/resume, **Ctrl+S** to stop.

---

## Requirements

- **Windows** (WASAPI loopback)
- **.NET 8 SDK**
- **CSCore** (NuGet restored automatically)

---

## Build & Run

### Development (run locally)

```bash
dotnet restore
dotnet run --project Hearbud/Hearbud.csproj
```

### Production Build (for distribution)

Build standalone executables for both x64 and ARM64 Windows:

```bash
# Clean previous builds first (recommended)
dotnet clean -c Release

# Build for x64 Windows (most common)
dotnet publish Hearbud/Hearbud.csproj -c Release -r win-x64 --self-contained -o ./dist/win-x64

# Build for ARM64 Windows
dotnet publish Hearbud/Hearbud.csproj -c Release -r win-arm64 --self-contained -o ./dist/win-arm64
```

**Output locations:**
- x64: `dist/win-x64/Hearbud.exe`
- ARM64: `dist/win-arm64/Hearbud.exe`

**Notes:**
- `--self-contained` includes .NET runtime (no installation required for users)
- `-p:PublishSingleFile=true` creates a single .exe file
- Distribute both versions if you want to support all Windows architectures

---

## Testing

Tests are written with **xUnit** and live in `Hearbud.Tests/`. They target `net8.0-windows` and must be run on Windows.

```bash
# Restore dependencies (first time only)
dotnet restore

# Run the full test suite
dotnet test

# Run with verbose output
dotnet test --logger "console;verbosity=detailed"

# Run a single test class (e.g., DbfsTests)
dotnet test --filter "FullyQualifiedName~DbfsTests"

# Run a single test method
dotnet test --filter "FullyQualifiedName~Hearbud.Tests.DbfsTests.ToDbfs_ReturnsExpectedValue"
```

Code coverage is collected via `coverlet.collector`:

```bash
dotnet test --collect:"XPlat Code Coverage"
```

For manual/integration testing checklists (audio hardware, gain controls, MP3/Opus encoding, edge cases), see [docs/CONTRIBUTING.md](docs/CONTRIBUTING.md#testing-guidelines).

---

## Documentation

For detailed architecture, contributing guidelines, and troubleshooting, see [docs/](docs/) folder:

- **[ARCHITECTURE](docs/ARCHITECTURE.md)** - System architecture, data flow, design decisions
- **[WORKING_WITH_AUDIO](docs/WORKING_WITH_AUDIO.md)** - Audio/DSP theory, WASAPI specifics
- **[CONTRIBUTING](docs/CONTRIBUTING.md)** - Development setup, code conventions
- **[TROUBLESHOOTING](docs/TROUBLESHOOTING.md)** - Common issues and solutions

---
