using System;
using System.IO;
using System.Text.Json;

namespace Hearbud
{
    /// <summary>
    /// Represents the application settings, providing methods to load, save, and validate configuration.
    /// </summary>
    public sealed class AppSettings
    {
        public string MicName { get; set; } = "";
        public string SpeakerName { get; set; } = "";
        public string LoopbackName { get; set; } = "Auto (match speaker)";

        // Starred sources, favorite-toggled from the device headers (mic and
        // speaker are independent). Auto-selected on startup and refresh when
        // present; empty means no favorite. Stale names are ignored at use.
        public string FavoriteMicName { get; set; } = "";
        public string FavoriteSpeakerName { get; set; } = "";
        public string OutputDir { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Recordings");

        // Legacy display string kept for backward compat.
        // It is not actively used or saved by new versions.
        public string? Mp3Quality { get; set; }

        // Legacy mix-quality input: 0 meant "WAV master", >0 the MP3 bitrate.
        // Bitrate presets were dropped (speech is encoded at fixed bitrates in
        // MixFormatPolicy), so this only exists to migrate old configs and is
        // nulled out on Save.
        public int? Mp3BitrateKbps { get; set; }

        // Lossy encoding of the combined mix: "wav" (WAV master only) | "mp3" | "opus".
        // The bitrate is chosen automatically in MixFormatPolicy.
        public const string DefaultMixFormat = "mp3";
        public string MixFormat { get; set; } = DefaultMixFormat;

        /// <summary>Parsed <see cref="MixFormat"/>; unknown/empty falls back to MP3.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public MixOutputFormat MixOutput => MixFormatPolicy.Parse(MixFormat);

        // Live upload proxies of the mic/system stems ("off" | "mp3" | "opus").
        // Off by default: opt-in, since it costs a little CPU while recording.
        // Fixed bitrates live in StemProxyPolicy (MP3 128k sys / 96k mono mic,
        // Opus 96k sys / 48k mono mic). WAV masters are still written.
        public const string DefaultStemProxies = "off";
        public string StemProxies { get; set; } = DefaultStemProxies;

        public double MicGain { get; set; } = 1.0;
        public double LoopGain { get; set; } = 1.0;
        public bool IncludeMic { get; set; } = true;
        public bool IncludeSystem { get; set; } = true;
        public bool WriteStems { get; set; } = true;

        // GAP-09 auto-stop / auto-split limits. 0 = off.
        public double AutoStopMinutes { get; set; }
        public double AutoStopSizeMb { get; set; }
        public bool SplitInsteadOfStop { get; set; }

        // GAP-09 #4: countdown before recording starts. 0 = off, else seconds.
        public int CountdownSeconds { get; set; }

        // GAP-09 #6: in-app remappable hotkeys (window-focused scope only;
        // system-wide RegisterHotKey is phase 2). Canonical "Ctrl+R" form via
        // KeyGestureConverter round-trip; invalid values fall back to defaults.
        public const string DefaultStartHotkey = "Ctrl+R";
        public const string DefaultPauseHotkey = "Ctrl+P";
        public const string DefaultStopHotkey = "Ctrl+S";

        public string StartHotkey { get; set; } = DefaultStartHotkey;
        public string PauseHotkey { get; set; } = DefaultPauseHotkey;
        public string StopHotkey { get; set; } = DefaultStopHotkey;

        /// <summary>
        /// Normalizes a hotkey string through KeyGestureConverter. Returns false
        /// when the input is null/empty or does not parse; normalized holds the
        /// canonical display string (e.g. "Ctrl+R") on success. Never throws
        /// for bad input (any converter failure yields false and the caller
        /// falls back to the default).
        /// </summary>
        public static bool TryNormalizeHotkey(string? input, out string normalized)
        {
            normalized = "";
            try
            {
                if (string.IsNullOrWhiteSpace(input))
                    return false;
                var conv = new System.Windows.Input.KeyGestureConverter();
                if (conv.ConvertFromString(input.Trim()) is not System.Windows.Input.KeyGesture gesture)
                    return false;
                var s = conv.ConvertToString(gesture);
                if (string.IsNullOrWhiteSpace(s))
                    return false;
                normalized = s;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ConfigPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".hearbud_config.json");

        private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };

        /// <summary>
        /// Loads settings from the configuration file, validating values to ensure they are within safe ranges.
        /// </summary>
        /// <returns>The loaded <see cref="AppSettings"/> instance, or a new instance if loading fails.</returns>
        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var s = JsonSerializer.Deserialize<AppSettings>(json);
                    if (s != null)
                    {
                        s.Validate();
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        /// <summary>
        /// Validates setting values and clamps them to valid ranges to prevent crashes or unexpected behavior.
        /// </summary>
        private void Validate()
        {
            MicGain = Math.Clamp(MicGain, 0.0, 3.0);
            LoopGain = Math.Clamp(LoopGain, 0.0, 10.0);
            // Configs written before MixFormat existed expressed this as a
            // bitrate: 0 = WAV master, anything else = MP3. Presets are gone,
            // so only the container choice survives.
            if (Mp3BitrateKbps is int legacyKbps)
                MixFormat = legacyKbps > 0 ? "mp3" : "wav";
            MixFormat = MixFormatPolicy.Tag(MixFormatPolicy.Parse(MixFormat));
            Mp3BitrateKbps = null;
            // Unknown proxy tags (older/newer config, hand edits) fall back to off.
            StemProxies = StemProxyPolicy.Tag(StemProxyPolicy.Parse(StemProxies));

            if (double.IsNaN(AutoStopMinutes) || AutoStopMinutes < 0) AutoStopMinutes = 0;
            else AutoStopMinutes = Math.Min(AutoStopMinutes, 24 * 60);
            if (double.IsNaN(AutoStopSizeMb) || AutoStopSizeMb < 0) AutoStopSizeMb = 0;
            else AutoStopSizeMb = Math.Min(AutoStopSizeMb, 100_000);

            // GAP-09 #4: only the ComboBox values are valid; anything else is off.
            if (CountdownSeconds is not (0 or 3 or 5 or 10))
                CountdownSeconds = 0;

            if (string.IsNullOrWhiteSpace(OutputDir))
                OutputDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Recordings");

            if (string.IsNullOrWhiteSpace(FavoriteMicName)) FavoriteMicName = "";
            if (string.IsNullOrWhiteSpace(FavoriteSpeakerName)) FavoriteSpeakerName = "";

            if (!TryNormalizeHotkey(StartHotkey, out var start))
                StartHotkey = DefaultStartHotkey;
            else
                StartHotkey = start;
            if (!TryNormalizeHotkey(PauseHotkey, out var pause))
                PauseHotkey = DefaultPauseHotkey;
            else
                PauseHotkey = pause;
            if (!TryNormalizeHotkey(StopHotkey, out var stop))
                StopHotkey = DefaultStopHotkey;
            else
                StopHotkey = stop;
        }

        /// <summary>
        /// Saves the current settings to the configuration file.
        /// </summary>
        public void Save()
        {
            try
            {
                // To avoid confusion with legacy configs, we null out the old fields.
                this.Mp3Quality = null;
                this.Mp3BitrateKbps = null;
                var json = JsonSerializer.Serialize(this, IndentedOptions);
                File.WriteAllText(ConfigPath, json);
            }
            catch { /* ignore */ }
        }
    }
}
