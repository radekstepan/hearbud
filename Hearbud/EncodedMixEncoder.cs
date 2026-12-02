// ----------------------------------------------------------------------------------------------------
// PURPOSE
// ----------------------------------------------------------------------------------------------------
// Post-process encode of the combined mix (<base>-mix.wav) into the format chosen in Settings.
// The WAV master stays the source of truth; this only produces the upload-sized copy.
//
// Quality is fixed in MixFormatPolicy (speech): MP3 128k stereo, Opus 96k stereo. The mix can be
// wider than stereo (5.1 loopback), so the PCM is folded to at most two channels before encoding.
//
// Reuses the streaming encoders that also power the live stem proxies (StemProxyEncoder.cs):
// MP3 through Media Foundation, Opus through managed Concentus (no native DLL).
// Never throws except cancellation: failures come back as false plus an `error` so the
// WAV master survives.
// ----------------------------------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading;
using CSCore;
using CSCore.Codecs.WAV;

namespace Hearbud
{
    /// <summary>Encodes <c>*-mix.wav</c> into the configured lossy container.</summary>
    public static class EncodedMixEncoder
    {
        /// <summary>
        /// Encodes <paramref name="wavPath"/> to <paramref name="outPath"/>. Returns true when the
        /// output file exists and is non-empty. <paramref name="onProgress"/> gets 0-100 (may repeat).
        /// </summary>
        public static bool TryEncode(
            MixOutputFormat format, string wavPath, string outPath,
            Action<int>? onProgress, CancellationToken cancellationToken, out Exception? error)
        {
            error = null;
            if (!MixFormatPolicy.IsEncoded(format)) return false;
            if (string.IsNullOrWhiteSpace(wavPath) || string.IsNullOrWhiteSpace(outPath)) return false;

            IStemProxyEncoder? encoder = null;
            bool failed = false;
            try
            {
                using var reader = new WaveFileReader(wavPath);
                if (reader.Length <= 0) return false;
                long totalBytes = reader.Length;

                IWaveSource source = reader;
                bool disposeSource = false;
                try
                {
                    if (reader.WaveFormat.BitsPerSample != 16)
                    {
                        var samples = reader.ToSampleSource();
                        source = samples.ToWaveSource(16);
                        disposeSource = true;
                    }

                    CSCore.WaveFormat fmt = source.WaveFormat;
                    int sourceChannels = Math.Max(1, fmt.Channels);
                    int targetChannels = MixFormatPolicy.Channels(sourceChannels);
                    encoder = Create(format, outPath, fmt.SampleRate, targetChannels);

                    byte[] pcm = new byte[1 << 16];
                    byte[] fold = new byte[1 << 16];
                    int read;
                    while ((read = source.Read(pcm, 0, pcm.Length)) > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (targetChannels == sourceChannels)
                        {
                            encoder.Write(pcm, read);
                        }
                        else
                        {
                            int written = StemProxyPolicy.DownmixPcm16(
                                pcm, read, sourceChannels, targetChannels, fold);
                            if (written > 0) encoder.Write(fold, written);
                        }

                        if (onProgress != null && totalBytes > 0)
                        {
                            long position = reader.Position;
                            int percent = (int)Math.Clamp(position * 100 / totalBytes, 0, 100);
                            onProgress(percent);
                        }
                    }

                    encoder.Finish();
                }
                finally
                {
                    if (disposeSource && source is IDisposable disposable) disposable.Dispose();
                }

                return File.Exists(outPath) && new FileInfo(outPath).Length > 0;
            }
            catch (OperationCanceledException)
            {
                failed = true;
                throw;
            }
            catch (Exception ex)
            {
                failed = true;
                error = ex;
                return false;
            }
            finally
            {
                // Dispose before cleanup: the encoder owns the file stream, so a
                // delete while it is open would fail on Windows.
                try { encoder?.Dispose(); } catch { }
                // A half-written container is not playable; the WAV master stays.
                if (failed) TryDelete(outPath);
            }
        }

        /// <summary>Removes a partial encode; best-effort, safe when the file never existed.</summary>
        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { /* the caller only reports the encode as failed */ }
        }

        private static IStemProxyEncoder Create(
            MixOutputFormat format, string path, int sampleRate, int channels)
            => format == MixOutputFormat.Opus
                ? new OpusStemEncoder(path, sampleRate, channels, MixFormatPolicy.OpusKbps)
                : new Mp3StemEncoder(path, new CSCore.WaveFormat(sampleRate, 16, channels), MixFormatPolicy.Mp3Kbps);
    }
}
