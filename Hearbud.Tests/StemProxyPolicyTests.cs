using System;
using System.IO;
using Xunit;

namespace Hearbud.Tests;

/// <summary>
/// Live stem proxies: settings parsing plus the PCM16 channel fold that feeds
/// MP3/Opus. Pure functions — no audio devices, no encoders, so these run on
/// any OS in CI. Encoder wiring itself is covered manually (Media Foundation
/// needs a Windows voice engine).
/// </summary>
public class StemProxyPolicyTests
{
    // ── Settings parsing ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("off", StemProxyFormat.Off)]
    [InlineData("mp3", StemProxyFormat.Mp3)]
    [InlineData("opus", StemProxyFormat.Opus)]
    [InlineData("MP3", StemProxyFormat.Mp3)]
    [InlineData("OPUS", StemProxyFormat.Opus)]
    [InlineData(" Off ", StemProxyFormat.Off)]
    public void Parse_KnownTags_MapToFormat(string tag, StemProxyFormat expected)
        => Assert.Equal(expected, StemProxyPolicy.Parse(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("flac")]
    [InlineData("wav")]
    public void Parse_UnknownOrEmpty_IsOff(string? tag)
        => Assert.Equal(StemProxyFormat.Off, StemProxyPolicy.Parse(tag));

    [Theory]
    [InlineData(StemProxyFormat.Off, "off", "")]
    [InlineData(StemProxyFormat.Mp3, "mp3", ".mp3")]
    [InlineData(StemProxyFormat.Opus, "opus", ".opus")]
    public void TagAndExtension_AreCanonical(StemProxyFormat format, string tag, string ext)
    {
        Assert.Equal(tag, StemProxyPolicy.Tag(format));
        Assert.Equal(ext, StemProxyPolicy.Extension(format));
    }

    [Fact]
    public void ParseTag_RoundTrips_ForEveryFormat()
    {
        foreach (var format in Enum.GetValues<StemProxyFormat>())
            Assert.Equal(format, StemProxyPolicy.Parse(StemProxyPolicy.Tag(format)));
    }

    // ── Bitrate policy (the product decision) ───────────────────────────────

    [Fact]
    public void Bitrates_MatchFixedProductDecision()
    {
        Assert.Equal(128, StemProxyPolicy.SystemBitrateKbps(StemProxyFormat.Mp3));
        Assert.Equal(96, StemProxyPolicy.MicBitrateKbps(StemProxyFormat.Mp3));
        Assert.Equal(96, StemProxyPolicy.SystemBitrateKbps(StemProxyFormat.Opus));
        Assert.Equal(48, StemProxyPolicy.MicBitrateKbps(StemProxyFormat.Opus));
        Assert.Equal(0, StemProxyPolicy.SystemBitrateKbps(StemProxyFormat.Off));
        Assert.Equal(0, StemProxyPolicy.MicBitrateKbps(StemProxyFormat.Off));
    }

    [Fact]
    public void MicIsAlwaysMono_SoUploadHalves()
    {
        Assert.Equal(1, StemProxyPolicy.MicChannels(1));
        Assert.Equal(1, StemProxyPolicy.MicChannels(2));
        Assert.Equal(1, StemProxyPolicy.MicChannels(6));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(6, 2)]
    [InlineData(8, 2)]
    public void SystemChannels_ClampToStereo(int stemChannels, int expected)
        => Assert.Equal(expected, StemProxyPolicy.SystemChannels(stemChannels));

    // ── Downmix ─────────────────────────────────────────────────────────────

    private static byte[] Pcm16(params short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            bytes[i * 2] = (byte)(samples[i] & 0xFF);
            bytes[i * 2 + 1] = (byte)((samples[i] >> 8) & 0xFF);
        }
        return bytes;
    }

    private static short[] ReadPcm16(byte[] bytes, int countShort)
    {
        var out_ = new short[countShort];
        for (int i = 0; i < countShort; i++)
            out_[i] = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
        return out_;
    }

    [Fact]
    public void Downmix_MonoToStereo_Duplicates()
    {
        byte[] src = Pcm16(1000, -2000);
        byte[] dst = new byte[8];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 1, 2, dst);
        Assert.Equal(8, written);
        Assert.Equal(new short[] { 1000, 1000, -2000, -2000 }, ReadPcm16(dst, 4));
    }

    [Fact]
    public void Downmix_StereoToMono_AveragesChannels()
    {
        byte[] src = Pcm16(1000, 3000, -1000, -3000);
        byte[] dst = new byte[4];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 2, 1, dst);
        Assert.Equal(4, written);
        // (1000+3000)/2 = 2000; (-1000 + -3000)/2 = -2000 (integer division).
        Assert.Equal(new short[] { 2000, -2000 }, ReadPcm16(dst, 2));
    }

    [Fact]
    public void Downmix_StereoToStereo_IsPassThrough()
    {
        byte[] src = Pcm16(10, 20, 30, 40);
        byte[] dst = new byte[src.Length];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 2, 2, dst);
        Assert.Equal(src.Length, written);
        Assert.Equal(new short[] { 10, 20, 30, 40 }, ReadPcm16(dst, 4));
    }

    [Fact]
    public void Downmix_SixChannelsToStereo_KeepsFrontPair()
    {
        // Frame 0: L=1,R=2,C=3,LFE=4,SL=5,SR=6 (LFE and centre dropped for the proxy).
        byte[] src = Pcm16(1, 2, 3, 4, 5, 6);
        byte[] dst = new byte[4];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 6, 2, dst);
        Assert.Equal(4, written);
        Assert.Equal(new short[] { 1, 2 }, ReadPcm16(dst, 2));
    }

    [Fact]
    public void Downmix_SixChannelsToMono_AveragesFrontPair()
    {
        // (1 + 2) / 2 = 1 with integer division.
        byte[] src = Pcm16(1, 2, 3, 4, 5, 6);
        byte[] dst = new byte[2];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 6, 1, dst);
        Assert.Equal(2, written);
        Assert.Equal(new short[] { 1 }, ReadPcm16(dst, 1));
    }

    [Fact]
    public void Downmix_MonoToMono_IsPassThrough()
    {
        byte[] src = Pcm16(-5, 5);
        byte[] dst = new byte[4];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 1, 1, dst);
        Assert.Equal(4, written);
        Assert.Equal(new short[] { -5, 5 }, ReadPcm16(dst, 2));
    }

    [Fact]
    public void Downmix_MultipleFrames_KeepsFrameAlignment()
    {
        // Two stereo frames -> two mono samples.
        byte[] src = Pcm16(100, 200, 300, 400);
        byte[] dst = new byte[4];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 2, 1, dst);
        Assert.Equal(4, written);
        Assert.Equal(new short[] { 150, 350 }, ReadPcm16(dst, 2));
    }

    // ── Guard rails: must never throw, never overrun the destination ────────

    [Fact]
    public void Downmix_NullOrEmpty_ReturnsZero()
    {
        Assert.Equal(0, StemProxyPolicy.DownmixPcm16(null!, 0, 2, 2, new byte[8]));
        Assert.Equal(0, StemProxyPolicy.DownmixPcm16(new byte[8], 0, 2, 2, new byte[8]));
        Assert.Equal(0, StemProxyPolicy.DownmixPcm16(new byte[8], 8, 0, 2, new byte[8]));
        Assert.Equal(0, StemProxyPolicy.DownmixPcm16(new byte[8], 8, 2, 2, null!));
    }

    [Fact]
    public void Downmix_DestinationTooSmall_ReturnsZero_NoOverrun()
    {
        byte[] src = Pcm16(1, 2, 3, 4);
        byte[] tooSmall = new byte[2];
        Assert.Equal(0, StemProxyPolicy.DownmixPcm16(src, src.Length, 2, 2, tooSmall));
        Assert.Equal(new byte[2], tooSmall);
    }

    [Fact]
    public void Downmix_PartialFrame_IsIgnored_NoOverrun()
    {
        // 3 shorts at 2ch = 1.5 frames -> one whole frame only.
        byte[] src = Pcm16(10, 20, 30);
        byte[] dst = new byte[4];
        int written = StemProxyPolicy.DownmixPcm16(src, src.Length, 2, 2, dst);
        Assert.Equal(4, written);
        Assert.Equal(new short[] { 10, 20 }, ReadPcm16(dst, 2));
    }

    // ── Settings integration ───────────────────────────────────────────────

    // NOTE: no config-file round-trip here on purpose — AppSettingsTests already
    // owns ~/.hearbud_config.json and xUnit runs classes in parallel, so touching
    // it from a second class would race. Normalization is covered via Parse above.

    [Fact]
    public void AppSettings_Default_ProxyIsOff()
        => Assert.Equal(StemProxyFormat.Off, StemProxyPolicy.Parse(new AppSettings().StemProxies));

    [Fact]
    public void AppSettings_Default_StemProxiesTag_IsOff()
        => Assert.Equal("off", AppSettings.DefaultStemProxies);

    [Fact]
    public void AppSettings_OpusTag_ParsesToOpus()
        => Assert.Equal(StemProxyFormat.Opus, StemProxyPolicy.Parse("opus"));
}
