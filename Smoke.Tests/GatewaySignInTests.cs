using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The account the gateway page signs in with. The password is never part of these settings - it is the
/// secret of a Vault entry - so what has to be right is which entry is named, which account that entry
/// chooses, and what the page is allowed to claim it will do.
/// </summary>
public sealed class GatewaySignInTests
{
    private static (string? Username, string? Secret, string? Url) Entry(string user, string? secret) => (user, secret, null);

    // --- what the settings hold ---

    [Fact]
    public void A_new_PC_names_the_reader_entry_and_falls_back_to_the_keys()
    {
        var cfg = new GatewaySettings();

        // The entry is named from the start, so Connect only needs the account and its password.
        Assert.Equal(GatewaySettings.DefaultVaultEntry, cfg.VaultEntry);
        // Until a password is stored, the account is the one the .ssh key belongs to.
        Assert.Equal("aiadmin", cfg.User);
    }

    [Fact]
    public void Saving_copies_the_entry_and_the_account()
    {
        var cfg = new GatewaySettings();
        cfg.ApplyFrom(new GatewaySettings { Host = cfg.Host, User = "aiwho", VaultEntry = " AI gateway " });

        Assert.Equal("aiwho", cfg.User);
        Assert.Equal("AI gateway", cfg.VaultEntry);
    }

    [Fact]
    public void An_empty_entry_means_keys_and_does_not_keep_the_old_one()
    {
        var cfg = new GatewaySettings { VaultEntry = "AI gateway", User = "aiwho" };
        cfg.ApplyFrom(new GatewaySettings { Host = cfg.Host, User = cfg.User, VaultEntry = "" });

        // "Use my .ssh keys" sends an empty name on purpose: unlike the other fields, clearing it means something.
        Assert.Equal("", cfg.VaultEntry);
    }

    // --- what the page may claim this PC will do ---

    [Fact]
    public void A_stored_password_signs_in_as_the_account_the_entry_names()
    {
        var signIn = SnapshotReader.DecideSignIn("aiadmin", "AI gateway", Entry("aiwho", "1"), keyCount: 1, lockedKeys: 0);

        // The Vault account wins over the one in the settings: that is what makes a PC with no key work.
        Assert.Equal(SnapshotReader.SignIn.Vault, signIn.Via);
        Assert.Equal("aiwho", signIn.User);
        Assert.True(signIn.AnyWay);
    }

    [Fact]
    public void An_entry_without_a_password_uses_the_keys_but_keeps_its_account()
    {
        var signIn = SnapshotReader.DecideSignIn("aiadmin", "AI gateway", Entry("aiwho", null), keyCount: 1, lockedKeys: 0);

        // Nothing to send as a password, so the keys - and the page names the account those keys are tried for.
        Assert.Equal(SnapshotReader.SignIn.Keys, signIn.Via);
        Assert.Equal("aiwho", signIn.User);
    }

    [Fact]
    public void With_no_entry_named_the_account_is_the_one_the_key_belongs_to()
    {
        var signIn = SnapshotReader.DecideSignIn("aiadmin", "", null, keyCount: 1, lockedKeys: 0);

        Assert.Equal(SnapshotReader.SignIn.Keys, signIn.Via);
        Assert.Equal("aiadmin", signIn.User);
    }

    [Fact]
    public void A_PC_with_neither_says_so_instead_of_connecting_anyway()
    {
        var signIn = SnapshotReader.DecideSignIn("aiadmin", "AI gateway", Entry("aiwho", ""), keyCount: 0, lockedKeys: 2);

        Assert.Equal(SnapshotReader.SignIn.None, signIn.Via);
        Assert.False(signIn.AnyWay);
        // Why there are no keys even though the folder has files: pass phrases Smoke cannot unlock.
        Assert.Equal(2, signIn.LockedKeys);
    }

    // --- switching the sign-in over ---

    [Fact]
    public void Going_back_to_the_keys_restores_the_account_they_belong_to()
    {
        var cfg = new GatewaySettings();
        cfg.SignInWithVault("AI gateway", "aiwho");

        // The reader account replaces User, so the key account has to be kept somewhere or the keys
        // button would offer them for an account they were never made for.
        Assert.Equal("aiadmin", cfg.KeyUser);

        cfg.SignInWithKeys("");

        Assert.Equal("", cfg.VaultEntry);
        Assert.Equal("aiadmin", cfg.User);
    }

    [Fact]
    public void A_typed_account_for_the_keys_wins_over_the_remembered_one()
    {
        var cfg = new GatewaySettings();
        cfg.SignInWithVault("AI gateway", "aiwho");
        cfg.SignInWithKeys("someone-else");

        Assert.Equal("someone-else", cfg.User);
    }

    [Fact]
    public void Pressing_Connect_twice_does_not_lose_the_key_account()
    {
        var cfg = new GatewaySettings();
        cfg.SignInWithVault("AI gateway", "aiwho");
        cfg.SignInWithVault("AI gateway copy", "aiwho2");

        Assert.Equal("aiadmin", cfg.KeyUser);
    }

    [Fact]
    public void A_client_that_sends_no_key_account_falls_back_to_the_default()
    {
        var cfg = new GatewaySettings { KeyUser = "pc-key-account" };
        cfg.ApplyFrom(new GatewaySettings { Host = cfg.Host });

        // Like every other field, one an older client does not send arrives as its default. The page
        // sends the settings back as it received them, so this only happens to a client that has no field.
        Assert.Equal(GatewaySettings.DefaultUser, cfg.KeyUser);
    }

    // --- the Vault entry it writes into ---

    [Fact]
    public void A_Vault_entry_that_is_not_the_gateways_own_is_never_rewritten()
    {
        // Saving the reader account under someone else's entry name would leave that entry's password
        // under a new username, ready to be offered to whatever server the settings point at.
        var clash = GatewayManager.ClashWithOtherEntry("GitLab", ("gitlab-user", "1", "https://gitlab.com"));

        Assert.NotNull(clash);
        Assert.Contains("GitLab", clash!);

        // Its own entry, seen again after a Host change, is replaced in place.
        Assert.Null(GatewayManager.ClashWithOtherEntry("AI gateway", ("aiwho", "1", "ssh://192.168.1.31:22")));
        Assert.Null(GatewayManager.ClashWithOtherEntry("AI gateway", null));
    }
}
