using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>Plain data must read exactly as before encryption existed, and encrypted data must round-trip only with the right passphrase.</summary>
public sealed class SyncCryptoTests : IDisposable
{
    private const string Repo = "test-owner/smoke-data";
    private readonly string _folder;

    public SyncCryptoTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "smoke-crypto-" + Guid.NewGuid().ToString("N"));
        SyncCrypto.StateFolder = _folder;
    }

    public void Dispose()
    {
        SyncCrypto.Use(Repo, null);
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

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

    [Fact]
    public void Encrypted_text_round_trips_and_hides_the_content()
    {
        SyncCrypto.CreateRecord("correct horse");
        var sealed_ = SyncCrypto.Wrap("[{\"id\":\"secret-note\"}]");

        Assert.True(SyncCrypto.IsSealed(sealed_));
        Assert.DoesNotContain("secret-note", sealed_);
        Assert.Equal("[{\"id\":\"secret-note\"}]", SyncCrypto.Open(sealed_));
    }

    [Fact]
    public void A_wrong_passphrase_does_not_unlock()
    {
        var record = SyncCrypto.CreateRecord("correct horse");
        SyncCrypto.Use(Repo, null);
        File.Delete(Path.Combine(_folder, "sync-passphrase.bin"));

        Assert.False(SyncCrypto.Unlock("wrong", record));
        SyncCrypto.Use(Repo, record);
        Assert.Equal(SyncCrypto.Mode.Locked, SyncCrypto.Current);
    }

    [Fact]
    public void A_PC_without_the_passphrase_stays_locked_and_writes_nothing_plain()
    {
        var record = SyncCrypto.CreateRecord("correct horse");
        var sealed_ = SyncCrypto.Wrap("[1]");
        SyncCrypto.Use(Repo, null);
        File.Delete(Path.Combine(_folder, "sync-passphrase.bin"));

        SyncCrypto.Use(Repo, record);

        Assert.Equal(SyncCrypto.Mode.Locked, SyncCrypto.Current);
        Assert.Throws<InvalidOperationException>(() => SyncCrypto.Wrap("[2]"));
        Assert.Throws<InvalidOperationException>(() => SyncCrypto.Open(sealed_));
        Assert.True(SyncCrypto.Unlock("correct horse", record));
        Assert.Equal("[1]", SyncCrypto.Open(sealed_));
    }

    [Fact]
    public void A_record_that_disappears_keeps_the_PC_locked()
    {
        var record = SyncCrypto.CreateRecord("correct horse");
        SyncCrypto.Use(Repo, record);

        SyncCrypto.Use(Repo, null);

        Assert.Equal(SyncCrypto.Mode.Locked, SyncCrypto.Current);
        Assert.True(SyncCrypto.RecordMissing);
    }

    [Fact]
    public void Reset_clears_a_missing_record_so_a_new_passphrase_can_be_set()
    {
        var record = SyncCrypto.CreateRecord("correct horse");
        SyncCrypto.Use(Repo, record);
        SyncCrypto.Use(Repo, null);

        SyncCrypto.Forget(Repo);
        SyncCrypto.Use(Repo, null);

        Assert.Equal(SyncCrypto.Mode.Off, SyncCrypto.Current);
        Assert.False(SyncCrypto.RecordMissing);
    }

    [Fact]
    public void Two_repositories_on_one_PC_are_both_remembered()
    {
        const string other = "other-owner/smoke-data";
        var record = SyncCrypto.CreateRecord("correct horse");
        SyncCrypto.Use(Repo, record);
        SyncCrypto.Use(other, record);

        SyncCrypto.Use(Repo, null);

        Assert.Equal(SyncCrypto.Mode.Locked, SyncCrypto.Current);
        Assert.True(SyncCrypto.WasSeen(other));
    }
}
