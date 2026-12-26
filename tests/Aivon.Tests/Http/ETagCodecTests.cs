using Aivon.Api.Http;
using Xunit;

namespace Aivon.Tests.Http;

public sealed class ETagCodecTests
{
    [Fact]
    public void Rowversion_round_trips_as_opaque_strong_etag()
    {
        byte[] rowVersion = [0, 1, 2, 3, 4, 5, 6, 255];
        var etag = ETagCodec.Format(rowVersion);

        Assert.StartsWith("\"", etag);
        Assert.EndsWith("\"", etag);
        Assert.True(ETagCodec.TryParseIfMatch(etag, out var parsed));
        Assert.Equal(rowVersion, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("W/\"AQIDBAUGBwg\"")]
    [InlineData("\"AQIDBAUGBwg\", \"AgMEBQYHCAk\"")]
    [InlineData("\"not-base64!\"")]
    [InlineData("\"AQID\"")]
    public void Invalid_if_match_values_are_rejected(string? value)
    {
        Assert.False(ETagCodec.TryParseIfMatch(value, out var parsed));
        Assert.Empty(parsed);
    }

    [Fact]
    public void Format_rejects_non_sql_server_rowversion_length()
    {
        Assert.Throws<ArgumentException>(() => ETagCodec.Format([1, 2, 3]));
    }
}
