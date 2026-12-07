using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>Plain data must read exactly as before encryption existed, so existing repositories keep working.</summary>
public sealed class SyncCryptoTests
{
    [Theory]
    [InlineData("[{\"id\":\"a\"}]")]
    [InlineData("{\"lists\":[1]}")]
    [InlineData("null")]
    [InlineData("not json")]
    public void Plain_text_is_not_sealed_and_opens_as_it_is(string text)
    {
        Assert.False(SyncCrypto.IsSealed(text));
        Assert.Equal(text, SyncCrypto.Open(text));
    }

    [Fact]
    public void An_envelope_is_recognised_as_sealed()
    {
        Assert.True(SyncCrypto.IsSealed("{\"smokeEncrypted\":1,\"nonce\":\"n\",\"tag\":\"t\",\"data\":\"d\"}"));
    }
}
