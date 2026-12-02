using System;
using Xunit;

namespace Hearbud.Tests;

/// <summary>
/// Encoded combined-mix policy: parsing, fixed speech-first bitrates and the
/// channel clamp. Pure functions — no encoders, so they run on any OS.
/// </summary>
public class MixFormatPolicyTests
{
    [Theory]
    [InlineData("wav", MixOutputFormat.Wav)]
    [InlineData("mp3", MixOutputFormat.Mp3)]
    [InlineData("opus", MixOutputFormat.Opus)]
    [InlineData("WAV", MixOutputFormat.Wav)]
    [InlineData("MP3", MixOutputFormat.Mp3)]
    [InlineData(" Opus ", MixOutputFormat.Opus)]
    public void Parse_KnownTags_MapToFormat(string tag, MixOutputFormat expected)
        => Assert.Equal(expected, MixFormatPolicy.Parse(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("flac")]
    [InlineData("aac")]
    public void Parse_UnknownOrEmpty_IsMp3(string? tag)
        => Assert.Equal(MixOutputFormat.Mp3, MixFormatPolicy.Parse(tag));

    [Theory]
    [InlineData(MixOutputFormat.Wav, "wav", "")]
    [InlineData(MixOutputFormat.Mp3, "mp3", ".mp3")]
    [InlineData(MixOutputFormat.Opus, "opus", ".opus")]
    public void TagAndExtension_AreCanonical(MixOutputFormat format, string tag, string ext)
    {
        Assert.Equal(tag, MixFormatPolicy.Tag(format));
        Assert.Equal(ext, MixFormatPolicy.Extension(format));
        Assert.Equal(format, MixFormatPolicy.Parse(MixFormatPolicy.Tag(format)));
    }

    [Fact]
    public void Bitrates_MatchFixedProductDecision()
    {
        Assert.Equal(128, MixFormatPolicy.BitrateKbps(MixOutputFormat.Mp3));
        Assert.Equal(96, MixFormatPolicy.BitrateKbps(MixOutputFormat.Opus));
        Assert.Equal(0, MixFormatPolicy.BitrateKbps(MixOutputFormat.Wav));
    }

    [Fact]
    public void IsEncoded_OnlyForLossyContainers()
    {
        Assert.False(MixFormatPolicy.IsEncoded(MixOutputFormat.Wav));
        Assert.True(MixFormatPolicy.IsEncoded(MixOutputFormat.Mp3));
        Assert.True(MixFormatPolicy.IsEncoded(MixOutputFormat.Opus));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(6, 2)]
    [InlineData(8, 2)]
    public void Channels_ClampToStereo(int source, int expected)
        => Assert.Equal(expected, MixFormatPolicy.Channels(source));

    [Fact]
    public void AppSettings_Default_MixFormat_IsMp3()
        => Assert.Equal("mp3", AppSettings.DefaultMixFormat);

    [Fact]
    public void AppSettings_MixOutput_ParsesPersistedTag()
    {
        var s = new AppSettings { MixFormat = "opus" };
        Assert.Equal(MixOutputFormat.Opus, s.MixOutput);
    }
}
