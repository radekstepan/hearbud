using System;
using System.IO;
using System.Text;
using System.Threading;
using Xunit;

namespace Hearbud.Tests;

/// <summary>
/// Post-process mix encode. Covers the managed Opus path (runs everywhere); MP3
/// needs Media Foundation and stays a manual/Windows check.
/// </summary>
public class EncodedMixEncoderTests : IDisposable
{
    private readonly string _tmp;

    public EncodedMixEncoderTests()
    {
        _tmp = Path.Combine(Path.GetTempPath(), "hearbud-mixenc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tmp);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch { }
        GC.SuppressFinalize(this);
    }

    /// <summary>Minimal PCM16 WAV; enough for the read/convert/encode path.</summary>
    private static string WriteWav(string path, int rate, int channels, double seconds)
    {
        int frames = (int)(rate * seconds);
        int dataBytes = frames * channels * 2;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)channels);
        bw.Write(rate);
        bw.Write(rate * channels * 2);
        bw.Write((short)(channels * 2));
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        for (int i = 0; i < frames; i++)
        {
            double tone = Math.Sin(2 * Math.PI * 440 * i / rate) * 8000;
            for (int c = 0; c < channels; c++) bw.Write((short)(tone / (c + 1)));
        }
        return path;
    }

    [Fact]
    public void Opus_WritesDecodableContainer_AndReportsProgress()
    {
        string wav = WriteWav(Path.Combine(_tmp, "mix.wav"), 44100, 2, 0.3);
        string opus = Path.Combine(_tmp, "mix.opus");
        int lastPercent = -1;

        bool ok = EncodedMixEncoder.TryEncode(
            MixOutputFormat.Opus, wav, opus,
            percent => lastPercent = percent, CancellationToken.None, out Exception? error);

        Assert.Null(error);
        Assert.True(ok);
        Assert.Equal(100, lastPercent);
        Assert.True(new FileInfo(opus).Length > 0);
        using var fs = new FileStream(opus, FileMode.Open, FileAccess.Read);
        byte[] magic = new byte[4];
        fs.ReadExactly(magic, 0, 4);
        Assert.Equal("OggS", Encoding.ASCII.GetString(magic));
    }

    [Fact]
    public void Opus_AcceptsMonoAndWideSources()
    {
        string mono = WriteWav(Path.Combine(_tmp, "mono.wav"), 48000, 1, 0.2);
        string monoOut = Path.Combine(_tmp, "mono.opus");
        Assert.True(EncodedMixEncoder.TryEncode(
            MixOutputFormat.Opus, mono, monoOut, null, CancellationToken.None, out _));

        string wide = WriteWav(Path.Combine(_tmp, "wide.wav"), 48000, 6, 0.2);
        string wideOut = Path.Combine(_tmp, "wide.opus");
        Assert.True(EncodedMixEncoder.TryEncode(
            MixOutputFormat.Opus, wide, wideOut, null, CancellationToken.None, out _));
    }

    [Fact]
    public void WavFormat_IsANoOp()
    {
        string wav = WriteWav(Path.Combine(_tmp, "mix.wav"), 48000, 2, 0.1);
        string outPath = Path.Combine(_tmp, "should-not-exist.mp3");

        bool ok = EncodedMixEncoder.TryEncode(
            MixOutputFormat.Wav, wav, outPath, null, CancellationToken.None, out Exception? error);

        Assert.False(ok);
        Assert.Null(error);
        Assert.False(File.Exists(outPath));
    }

    [Fact]
    public void MissingSource_FailsSoftWithError()
    {
        string outPath = Path.Combine(_tmp, "missing.opus");
        bool ok = EncodedMixEncoder.TryEncode(
            MixOutputFormat.Opus, Path.Combine(_tmp, "nope.wav"), outPath,
            null, CancellationToken.None, out Exception? error);

        Assert.False(ok);
        Assert.NotNull(error);
        Assert.False(File.Exists(outPath));
    }

    [Fact]
    public void CancelledEncode_LeavesNoPartialFile()
    {
        string wav = WriteWav(Path.Combine(_tmp, "mix.wav"), 48000, 2, 1.0);
        string opus = Path.Combine(_tmp, "cancelled.opus");
        using var cts = new CancellationTokenSource();

        var ex = Assert.Throws<OperationCanceledException>(() =>
            EncodedMixEncoder.TryEncode(
                MixOutputFormat.Opus, wav, opus,
                _ => cts.Cancel(), cts.Token, out _));

        Assert.NotNull(ex);
        Assert.False(File.Exists(opus));
    }
}
