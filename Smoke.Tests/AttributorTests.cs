using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The slot -> client join. The engine never tags its slots, so these tests check the join itself:
/// when a name may be shown, and how sure it is allowed to claim to be.
/// </summary>
public sealed class AttributorTests
{
    // A gateway clock half an hour ahead of UTC keeps the fixtures independent of the machine's zone.
    private const string Now = "2026-12-14T14:05:00+00:00";

    private static Snapshot Snap(int socketsAlpha = 1, int socketsBeta = 0, params string[] done) =>
        new()
        {
            ServerNow = Now,
            Map = new List<string> { "192.0.2.41|alpha|x", "192.0.2.42|beta|x" },
            Conns = new List<string>(),
            Hap = done.ToList(),
        };

    /// <summary>One finished request for `ip` at `hh:mm:ss` (the second is approximate).</summary>
    private static string Done(string ip, string time, int bytes = 0) =>
        $"2026-12-14T{time}+00:00 srvmachine haproxy[999]: {ip}:41000|192.0.2.10:4000|POST /v1/chat/completions HTTP/1.1|2026-12-14 14:04:52|1500/0/1/1499/1500|tot 1500 ms|st 200{(bytes > 0 ? $"|bytes {bytes}" : "")}|queue 0 ms";

    private static Attributor Build(Snapshot s, params (string Ip, int Sockets)[] conns)
    {
        s.Conns = conns.Select(c => $"{c.Sockets} {c.Ip}").ToList();
        return new Attributor(s);
    }

    private static DateTimeOffset At(string time) =>
        DateTimeOffset.Parse($"2026-12-14T{time}+00:00");

    [Fact]
    public void A_request_that_finished_just_as_the_slot_started_names_the_client_confidently()
    {
        var a = Build(Snap(done: new[] { Done("192.0.2.41", "14:04:54") }), ("192.0.2.41", 1));

        var g = a.ForStart(At("14:04:55"));

        Assert.Equal(GuessLevel.Confident, g.Level);
        Assert.Equal("alpha", g.Name);
    }

    [Fact]
    public void Two_clients_that_both_finished_just_before_the_start_stay_a_guess()
    {
        var a = Build(
            Snap(done: new[] { Done("192.0.2.41", "14:04:54"), Done("192.0.2.42", "14:04:53") }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"));

        Assert.Equal(GuessLevel.Guess, g.Level);
        Assert.NotNull(g.Alt);
    }

    [Fact]
    public void A_turn_after_a_short_idle_gap_is_only_a_weak_hint()
    {
        // Tier 2 reaches back five minutes; inside that window the name is shown, but only as a hint.
        var a = Build(Snap(done: new[] { Done("192.0.2.41", "14:01:00") }), ("192.0.2.41", 1));

        var g = a.ForStart(At("14:04:55"));

        Assert.Equal(GuessLevel.Weak, g.Level);
        Assert.Equal("alpha", g.Name);
    }

    [Fact]
    public void A_client_without_an_open_socket_is_never_named()
    {
        var a = Build(Snap(done: new[] { Done("192.0.2.41", "14:04:54") }));

        var g = a.ForStart(At("14:04:55"));

        Assert.Equal(GuessLevel.Unknown, g.Level);
        Assert.Null(g.Name);
    }

    [Fact]
    public void Socket_count_per_client_adds_up_across_its_addresses()
    {
        var a = Build(Snap(), ("192.0.2.41", 2), ("192.0.2.42", 1));

        Assert.Equal(2, a.SocketsFor("alpha"));
        Assert.Equal(1, a.SocketsFor("beta"));
        Assert.Equal(0, a.SocketsFor("Nobody"));
    }

    [Fact]
    public void Names_come_from_the_client_map_and_unknown_addresses_stay_addresses()
    {
        var a = Build(Snap(), ("192.0.2.41", 1));

        Assert.Equal("alpha", a.Name("192.0.2.41"));
        Assert.Equal("198.51.100.9", a.Name("198.51.100.9"));
    }

    // --- request size settles what timing cannot ---

    // A 40k-token prompt is a request of roughly 140 KB (about 3.5 bytes per token), and the
    // previous turn of the same conversation is a bit smaller - so 150 KB fits, 900 KB cannot.
    private const double Prompt40k = 40_000;

    [Fact]
    public void When_both_fit_the_timing_only_the_one_with_a_matching_size_is_named()
    {
        var a = Build(
            Snap(done: new[]
            {
                Done("192.0.2.41", "14:04:54", bytes: 150_000),  // alpha: the size fits
                Done("192.0.2.42", "14:04:53", bytes: 900_000),  // beta: far too big for 40k tok
            }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"), Prompt40k);

        Assert.Equal(GuessLevel.Confident, g.Level);
        Assert.Equal("alpha", g.Name);
        Assert.True(g.BySize);
    }

    [Fact]
    public void A_size_that_cannot_be_this_prompt_gives_the_slot_to_the_other_candidate()
    {
        // alpha fits the timing better (gap 0) but her 900 KB cannot be a 40k-token prompt;
        // beta finished a second earlier with a size that fits.
        var a = Build(
            Snap(done: new[]
            {
                Done("192.0.2.41", "14:04:55", bytes: 900_000),
                Done("192.0.2.42", "14:04:54", bytes: 150_000),
            }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"), Prompt40k);

        Assert.Equal("beta", g.Name);
        Assert.True(g.BySize);
    }

    [Fact]
    public void A_size_that_neither_candidate_can_rule_out_stays_a_guess()
    {
        var a = Build(
            Snap(done: new[]
            {
                Done("192.0.2.41", "14:04:54", bytes: 150_000),
                Done("192.0.2.42", "14:04:53", bytes: 120_000),
            }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"), Prompt40k);

        Assert.Equal(GuessLevel.Guess, g.Level);
        Assert.False(g.BySize);
    }

    [Fact]
    public void One_request_far_off_and_one_near_enough_is_still_the_near_one()
    {
        // A client may carry several conversations: any size that fits clears it,
        // a single far request alone does not convict it.
        var a = Build(
            Snap(done: new[]
            {
                Done("192.0.2.41", "14:04:50", bytes: 900_000),
                Done("192.0.2.41", "14:04:54", bytes: 150_000),
                Done("192.0.2.42", "14:04:53", bytes: 900_000),
            }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"), Prompt40k);

        Assert.Equal("alpha", g.Name);
        Assert.Equal(GuessLevel.Confident, g.Level);
    }

    [Fact]
    public void Without_a_prompt_size_the_timing_rules_alone_decide_as_before()
    {
        var a = Build(
            Snap(done: new[]
            {
                Done("192.0.2.41", "14:04:54", bytes: 150_000),
                Done("192.0.2.42", "14:04:53", bytes: 900_000),
            }),
            ("192.0.2.41", 1), ("192.0.2.42", 1));

        var g = a.ForStart(At("14:04:55"));

        Assert.Equal(GuessLevel.Guess, g.Level); // the sizes exist but the slot never told them
    }
}
