// ----------------------------------------------------------------------------------------------------
// PURPOSE
// ----------------------------------------------------------------------------------------------------
// Live, upload-friendly proxies of the two stems. The WAV masters stay the source of truth
// (crash-safe headers, lossless); these encoders run in parallel on the background writer
// thread so an MP3/Opus file is complete the moment recording stops — no post-process wait.
//
// The same MP3/Opus encoders are reused by EncodedMixEncoder for the post-process copy of the
// combined mix, so the stem proxies and the mix export share one codec implementation.
//
// Cost profile (measured upstream, documented in docs/ARCHITECTURE.md):
// - MP3 via Media Foundation: ~5-10% of one core for both stems on a slow laptop.
// - Opus via Concentus (managed, pure C#): similar or lower, no native DLL to ship.
// - RAM: encoder state + one scratch block each, a few MB total.
//
// SAFETY CONTRACT
// - Never called from a WASAPI callback; only from DiskWriteLoop (background thread).
// - Never throws: any encoder failure disables that proxy and leaves the WAV path untouched.
// - Bitrates are fixed per the product decision: MP3 system 128k / mic mono 96k,
//   Opus system 96k / mic mono 48k. Transparent for voice, small for upload.
//
// ----------------------------------------------------------------------------------------------------

using System;
using System.IO;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using CSCore.MediaFoundation;

namespace Hearbud
{
    /// <summary>Upload proxy codec for the mic/system stems.</summary>
    public enum StemProxyFormat
    {
        Off = 0,
        Mp3 = 1,
        Opus = 2,
    }

    /// <summary>
    /// Single source of truth for proxy codec policy: bitrates, channel layout,
    /// file extensions and the PCM16 downmix. Pure static helpers so they can be
    /// unit-tested without audio devices.
    /// </summary>
    public static class StemProxyPolicy
    {
        public const int Mp3SystemKbps = 128;
        public const int Mp3MicKbps = 96;
        public const int OpusSystemKbps = 96;
        public const int OpusMicKbps = 48;

        /// <summary>Opus always encodes at 48 kHz (the codec's preferred rate).</summary>
        public const int OpusEncoderRate = 48000;

        /// <summary>Parses a persisted setting; anything unknown is Off.</summary>
        public static StemProxyFormat Parse(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return StemProxyFormat.Off;
            if (string.Equals(value, "mp3", StringComparison.OrdinalIgnoreCase)) return StemProxyFormat.Mp3;
            if (string.Equals(value, "opus", StringComparison.OrdinalIgnoreCase)) return StemProxyFormat.Opus;
            return StemProxyFormat.Off;
        }

        /// <summary>Canonical persisted tag for <paramref name="format"/>.</summary>
        public static string Tag(StemProxyFormat format) => format switch
        {
            StemProxyFormat.Mp3 => "mp3",
            StemProxyFormat.Opus => "opus",
            _ => "off",
        };

        /// <summary>File extension (with dot) for the proxy container.</summary>
        public static string Extension(StemProxyFormat format) => format switch
        {
            StemProxyFormat.Mp3 => ".mp3",
            StemProxyFormat.Opus => ".opus",
            _ => "",
        };

        public static int SystemBitrateKbps(StemProxyFormat format) => format switch
        {
            StemProxyFormat.Mp3 => Mp3SystemKbps,
            StemProxyFormat.Opus => OpusSystemKbps,
            _ => 0,
        };

        public static int MicBitrateKbps(StemProxyFormat format) => format switch
        {
            StemProxyFormat.Mp3 => Mp3MicKbps,
            StemProxyFormat.Opus => OpusMicKbps,
            _ => 0,
        };

        /// <summary>System proxy keeps stereo but never more (5.1 loopback folds to front L/R).</summary>
        public static int SystemChannels(int stemChannels) => Math.Clamp(stemChannels, 1, 2);

        /// <summary>The microphone proxy is always mono: voice is mono, and it halves the upload.</summary>
        public static int MicChannels(int stemChannels) => 1;

        /// <summary>
        /// Converts interleaved PCM16 from <paramref name="srcCh"/> to 1 or 2 channels and
        /// writes it to <paramref name="dst"/>. Returns the number of bytes written.
        /// Downmix rules: mono to stereo duplicates; stereo/multichannel to mono averages
        /// L/R; more than stereo keeps the first two channels.
        /// </summary>
        public static int DownmixPcm16(byte[] src, int srcBytes, int srcCh, int dstCh, byte[] dst)
        {
            if (src == null || dst == null || srcBytes <= 0 || srcCh <= 0) return 0;
            if (dstCh < 1) dstCh = 1;
            if (dstCh > 2) dstCh = 2;
            int frameBytes = srcCh * 2;
            int frames = srcBytes / frameBytes;
            if (frames <= 0) return 0;
            int needed = frames * dstCh * 2;
            if (dst.Length < needed) return 0;

            int di = 0;
            if (srcCh == 1 && dstCh == 2)
            {
                for (int f = 0; f < frames; f++)
                {
                    short m = ReadPcm16(src, f * 2);
                    WritePcm16(dst, di, m);
                    WritePcm16(dst, di + 2, m);
                    di += 4;
                }
                return di;
            }
            if (srcCh == 1)
            {
                for (int f = 0; f < frames; f++) WritePcm16(dst, f * 2, ReadPcm16(src, f * 2));
                return frames * 2;
            }
            if (dstCh == 1)
            {
                for (int f = 0; f < frames; f++)
                {
                    int si = f * frameBytes;
                    int avg = (ReadPcm16(src, si) + ReadPcm16(src, si + 2)) / 2;
                    WritePcm16(dst, di, (short)avg);
                    di += 2;
                }
                return di;
            }
            for (int f = 0; f < frames; f++)
            {
                int si = f * frameBytes;
                WritePcm16(dst, di, ReadPcm16(src, si));
                WritePcm16(dst, di + 2, ReadPcm16(src, si + 2));
                di += 4;
            }
            return di;
        }

        private static short ReadPcm16(byte[] buf, int offset)
            => (short)(buf[offset] | (buf[offset + 1] << 8));

        private static void WritePcm16(byte[] buf, int offset, short value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
    }

    /// <summary>One live stem encoder. Implementations must never throw from these members.</summary>
    internal interface IStemProxyEncoder : IDisposable
    {
        string Path { get; }
        void Write(byte[] pcm16, int countBytes);
        void Finish();
    }

    /// <summary>
    /// MP3 proxy using Media Foundation's transcoder. Input is PCM16 at the stem
    /// format; the sink writer buffers and writes incrementally, so the file is
    /// uploadable while recording and finalized on <see cref="Finish"/>.
    ///
    /// NOTE: the stream overload is used on purpose. CSCore's path-based
    /// <c>CreateMP3Encoder</c> opens a FileStream with <c>_disposeBaseStream=false</c>,
    /// so nothing ever closes it and the file stays locked until a GC finalizer
    /// runs. Owning the FileStream here means Finish() releases it deterministically
    /// (important: the upload app reads these files at Stop).
    /// </summary>
    internal sealed class Mp3StemEncoder : IStemProxyEncoder
    {
        private readonly MediaFoundationEncoder _encoder;
        private readonly FileStream _file;
        private bool _closed;

        public Mp3StemEncoder(string path, CSCore.WaveFormat format, int bitrateKbps)
        {
            Path = path;
            _file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            try
            {
                _encoder = MediaFoundationEncoder.CreateMP3Encoder(format, _file, bitrateKbps * 1000);
            }
            catch
            {
                try { _file.Dispose(); } catch { }
                throw;
            }
        }

        public string Path { get; }

        public void Write(byte[] pcm16, int countBytes)
        {
            if (_closed || countBytes <= 0) return;
            try { _encoder.Write(pcm16, 0, countBytes); }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy", $"MP3 proxy '{Path}' write failed, proxy disabled: {ex.Message}");
                Finish();
            }
        }

        public void Finish()
        {
            if (_closed) return;
            _closed = true;
            try { _encoder.Dispose(); } catch (Exception ex) { CrashLog.LogOnly("StemProxy", $"MP3 proxy '{Path}' finalize failed: {ex.Message}"); }
            try { _file.Dispose(); } catch { }
        }

        public void Dispose()
        {
            Finish();
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>
    /// Opus/Ogg proxy using the managed Concentus encoder. No native libopus is
    /// shipped: <see cref="OpusCodecFactory"/> falls back to the pure C# encoder,
    /// which keeps the single-file build free of extra DLLs. The Ogg writer
    /// resamples from the stem rate to 48 kHz internally.
    /// </summary>
    internal sealed class OpusStemEncoder : IStemProxyEncoder
    {
        private readonly IOpusEncoder _encoder;
        private readonly OpusOggWriteStream _ogg;
        private readonly FileStream _file;
        private short[] _scratch = Array.Empty<short>();
        private bool _closed;

        public OpusStemEncoder(string path, int inputSampleRate, int channels, int bitrateKbps)
        {
            Path = path;
            _encoder = OpusCodecFactory.CreateEncoder(
                StemProxyPolicy.OpusEncoderRate, channels, OpusApplication.OPUS_APPLICATION_AUDIO);
            _encoder.Bitrate = bitrateKbps * 1000;
            _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            _ogg = new OpusOggWriteStream(
                _encoder, _file, fileTags: null,
                inputSampleRate: inputSampleRate <= 0 ? StemProxyPolicy.OpusEncoderRate : inputSampleRate,
                leaveOpen: true);
        }

        public string Path { get; }

        public void Write(byte[] pcm16, int countBytes)
        {
            if (_closed || countBytes <= 0) return;
            try
            {
                int samples = countBytes / 2;
                if (samples <= 0) return;
                if (_scratch.Length < samples) _scratch = new short[samples];
                for (int i = 0; i < samples; i++)
                    _scratch[i] = (short)(pcm16[i * 2] | (pcm16[i * 2 + 1] << 8));
                _ogg.WriteSamples(_scratch, 0, samples);
            }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy", $"Opus proxy '{Path}' write failed, proxy disabled: {ex.Message}");
                Finish();
            }
        }

        public void Finish()
        {
            if (_closed) return;
            _closed = true;
            try { _ogg.Finish(); } catch (Exception ex) { CrashLog.LogOnly("StemProxy", $"Opus proxy '{Path}' finalize failed: {ex.Message}"); }
            try { _file.Dispose(); } catch { }
            try { _encoder.Dispose(); } catch { }
        }

        public void Dispose()
        {
            Finish();
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>
    /// Owns both live proxies and does the channel fold. Created by
    /// <see cref="TryCreate"/>; a null result means "no proxies" and recording
    /// proceeds exactly as before. Fed only from the background writer thread.
    /// </summary>
    internal sealed class StemProxySet : IDisposable
    {
        private readonly IStemProxyEncoder? _system;
        private readonly IStemProxyEncoder? _mic;
        private readonly int _stemChannels;
        private readonly int _systemChannels;
        private byte[] _systemScratch = Array.Empty<byte>();
        private byte[] _micScratch = Array.Empty<byte>();

        private StemProxySet(
            IStemProxyEncoder? system, IStemProxyEncoder? mic,
            int stemChannels, int systemChannels)
        {
            _system = system;
            _mic = mic;
            _stemChannels = Math.Max(1, stemChannels);
            _systemChannels = Math.Max(1, systemChannels);
        }

        public string? SystemPath => _system?.Path;
        public string? MicPath => _mic?.Path;

        /// <summary>True when at least one proxy encoder is live.</summary>
        public bool Any => _system != null || _mic != null;

        /// <summary>
        /// Builds the proxy encoders. Never throws: any failure (missing MP3
        /// encoder, bad rate, IO error) logs once and returns null so the WAV
        /// master path is unaffected.
        /// </summary>
        public static StemProxySet? TryCreate(
            StemProxyFormat format, string systemPath, string micPath,
            int sampleRate, int stemChannels)
        {
            if (format == StemProxyFormat.Off) return null;
            int sysCh = StemProxyPolicy.SystemChannels(stemChannels);
            int micCh = StemProxyPolicy.MicChannels(stemChannels);
            IStemProxyEncoder? sys = null;
            IStemProxyEncoder? mic = null;
            try
            {
                sys = CreateEncoder(format, systemPath, sampleRate, sysCh,
                    StemProxyPolicy.SystemBitrateKbps(format));
            }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy",
                    $"System proxy unavailable ({StemProxyPolicy.Tag(format)}): {ex.GetType().Name}: {ex.Message}");
            }
            try
            {
                mic = CreateEncoder(format, micPath, sampleRate, micCh,
                    StemProxyPolicy.MicBitrateKbps(format));
            }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy",
                    $"Mic proxy unavailable ({StemProxyPolicy.Tag(format)}): {ex.GetType().Name}: {ex.Message}");
            }
            if (sys == null && mic == null) return null;
            return new StemProxySet(sys, mic, stemChannels, sysCh);
        }

        private static IStemProxyEncoder CreateEncoder(
            StemProxyFormat format, string path, int sampleRate, int channels, int bitrateKbps)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("empty proxy path", nameof(path));
            if (format == StemProxyFormat.Opus)
                return new OpusStemEncoder(path, sampleRate, channels, bitrateKbps);
            return new Mp3StemEncoder(path, new CSCore.WaveFormat(sampleRate, 16, channels), bitrateKbps);
        }

        /// <summary>Feeds one system stem block (already PCM16 interleaved at the stem format).</summary>
        public void WriteSystem(byte[] pcm16, int countBytes)
        {
            var enc = _system;
            if (enc == null || countBytes <= 0) return;
            try
            {
                if (_systemChannels == _stemChannels) { enc.Write(pcm16, countBytes); return; }
                if (_systemScratch.Length < countBytes) _systemScratch = new byte[countBytes];
                int written = StemProxyPolicy.DownmixPcm16(
                    pcm16, countBytes, _stemChannels, _systemChannels, _systemScratch);
                if (written > 0) enc.Write(_systemScratch, written);
            }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy", $"System proxy fold failed: {ex.Message}");
            }
        }

        /// <summary>Feeds one mic stem block; it is folded to mono for the proxy.</summary>
        public void WriteMic(byte[] pcm16, int countBytes)
        {
            var enc = _mic;
            if (enc == null || countBytes <= 0) return;
            try
            {
                if (_stemChannels == 1) { enc.Write(pcm16, countBytes); return; }
                if (_micScratch.Length < countBytes) _micScratch = new byte[countBytes];
                int written = StemProxyPolicy.DownmixPcm16(
                    pcm16, countBytes, _stemChannels, 1, _micScratch);
                if (written > 0) enc.Write(_micScratch, written);
            }
            catch (Exception ex)
            {
                CrashLog.LogOnly("StemProxy", $"Mic proxy fold failed: {ex.Message}");
            }
        }

        /// <summary>Finalizes both containers so file sizes are stable on disk.</summary>
        public void Finish()
        {
            _system?.Finish();
            _mic?.Finish();
        }

        public void Dispose()
        {
            try { _system?.Dispose(); } catch { }
            try { _mic?.Dispose(); } catch { }
            GC.SuppressFinalize(this);
        }
    }
}
