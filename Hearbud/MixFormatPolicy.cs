// ----------------------------------------------------------------------------------------------------
// PURPOSE
// ----------------------------------------------------------------------------------------------------
// Single source of truth for the encoded copy of the combined mix. Sessions are speech, so the
// quality is fixed instead of exposing bitrate presets: one transparent-enough setting per codec,
// chosen behind the scenes (same approach as the live stem proxies).
//
// - WAV master is always written; MP3/Opus are additive post-process encodes of <base>-mix.wav.
// - MP3 only exists on Windows (Media Foundation); Opus is the managed Concentus encoder.
// - The mix may be wider than stereo (5.1 loopback), so the encode folds to at most 2 channels.
//
// Pure static helpers: unit-testable without audio devices or encoders.
// ----------------------------------------------------------------------------------------------------

using System;

namespace Hearbud
{
    /// <summary>Lossy container for the combined mix. <see cref="Wav"/> means "no encode".</summary>
    public enum MixOutputFormat
    {
        Wav = 0,
        Mp3 = 1,
        Opus = 2,
    }

    /// <summary>Fixed quality policy for the encoded mix (speech-first, no user presets).</summary>
    public static class MixFormatPolicy
    {
        /// <summary>128 kbps stereo MP3 is transparent for voice and keeps the file small.</summary>
        public const int Mp3Kbps = 128;

        /// <summary>Opus reaches MP3-class quality well below 128k; 96k stereo leaves headroom.</summary>
        public const int OpusKbps = 96;

        /// <summary>Parses a persisted setting; anything unknown falls back to MP3.</summary>
        public static MixOutputFormat Parse(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return MixOutputFormat.Mp3;
            value = value.Trim();
            if (string.Equals(value, "wav", StringComparison.OrdinalIgnoreCase)) return MixOutputFormat.Wav;
            if (string.Equals(value, "opus", StringComparison.OrdinalIgnoreCase)) return MixOutputFormat.Opus;
            return MixOutputFormat.Mp3;
        }

        /// <summary>Canonical persisted tag for <paramref name="format"/>.</summary>
        public static string Tag(MixOutputFormat format) => format switch
        {
            MixOutputFormat.Wav => "wav",
            MixOutputFormat.Opus => "opus",
            _ => "mp3",
        };

        /// <summary>File extension (with dot) for the encoded mix, empty for WAV-only.</summary>
        public static string Extension(MixOutputFormat format) => format switch
        {
            MixOutputFormat.Mp3 => ".mp3",
            MixOutputFormat.Opus => ".opus",
            _ => "",
        };

        /// <summary>Codec display name for status/log lines.</summary>
        public static string CodecName(MixOutputFormat format) => format switch
        {
            MixOutputFormat.Mp3 => "MP3",
            MixOutputFormat.Opus => "Opus",
            _ => "WAV",
        };

        public static int BitrateKbps(MixOutputFormat format) => format switch
        {
            MixOutputFormat.Mp3 => Mp3Kbps,
            MixOutputFormat.Opus => OpusKbps,
            _ => 0,
        };

        /// <summary>The encoded mix never exceeds stereo; 5.1 loopback folds to front L/R.</summary>
        public static int Channels(int sourceChannels) => Math.Clamp(sourceChannels, 1, 2);

        /// <summary>True when the mix gets an extra encoded copy next to the WAV master.</summary>
        public static bool IsEncoded(MixOutputFormat format) => format != MixOutputFormat.Wav;
    }
}
