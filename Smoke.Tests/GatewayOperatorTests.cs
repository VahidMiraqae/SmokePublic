using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The admission edits: the operator IP list and the shared-client cap. What a snapshot carries
/// into the page, what values a change is allowed to name, and what the server's answer means.
/// Both live on the server (haproxy's operator file and its maxconn line); Smoke only names
/// one IP or one count per change and shows what came back.
/// </summary>
public sealed class GatewayOperatorTests
{
    private const string Now = "2026-12-14T14:05:00+03:30";

    // --- what one snapshot carries ---

    [Fact]
    public void The_operator_list_of_the_snapshot_reaches_the_page()
    {
        var snapshot = new Snapshot
        {
            ServerNow = Now,
            Operators = new List<string> { "192.168.1.41", "192.168.1.68" },
        };

        var view = new GatewayViewBuilder().Build(snapshot, new GatewaySettings());

        Assert.Equal(new[] { "192.168.1.41", "192.168.1.68" }, view.Operators);
    }

    [Fact]
    public void An_older_snapshot_script_answers_without_the_list_and_the_page_stays_up()
    {
        var snapshot = new Snapshot { ServerNow = Now };

        var view = new GatewayViewBuilder().Build(snapshot, new GatewaySettings());

        // No operators field in that JSON: the list is empty, not a crash, and the page can say so.
        Assert.Empty(view.Operators);
    }

    // --- what the page may even send ---

    [Theory]
    [InlineData("192.168.1.41", true)]
    [InlineData("10.0.0.1", true)]
    [InlineData("255.255.255.255", true)]
    [InlineData("256.1.1.1", false)]
    [InlineData("1.2.3", false)]
    [InlineData("1.2.3.4.5", false)]
    [InlineData("1.2.3.04", true)] // 04 is still 4, and haproxy reads it the same
    [InlineData("01.2.3.400", false)]
    [InlineData("", false)]
    [InlineData("1.2.3.4; rm -rf /", false)] // the command string is built from this: nothing but digits gets through
    [InlineData("1.2.3.-4", false)]
    public void Only_a_plain_IPv4_address_may_be_named(string ip, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidOperatorIp(ip));

    // --- what the server's answer means ---

    [Fact]
    public void An_accepted_change_carries_the_new_whole_list()
    {
        var (error, list, _) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41", "192.168.1.68", "192.168.1.99"], "sharedMax": 4, "ok": true, "error": null}""");

        Assert.Null(error);
        Assert.Equal(new[] { "192.168.1.41", "192.168.1.68", "192.168.1.99" }, list);
    }

    [Fact]
    public void A_refused_change_says_why_instead_of_a_bare_failure()
    {
        var (error, list, _) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41"], "sharedMax": 4, "ok": false, "error": "at least one operator IP must stay"}""");

        Assert.Equal("at least one operator IP must stay", error);
        Assert.Null(list);
    }

    [Fact]
    public void An_answer_without_ok_is_a_success_and_the_list_is_what_shows()
    {
        var (error, list, _) = GatewayManager.ParseOperatorAnswer("""{"operators": ["10.0.0.9"]}""");

        Assert.Null(error);
        Assert.Equal(new[] { "10.0.0.9" }, list);
    }

    [Fact]
    public void An_answer_that_names_no_list_says_nothing_about_the_list()
    {
        // The key being absent is not the server claiming nobody is an operator; the page keeps what
        // the server last reported instead of showing an empty list.
        var (error, list, shared) = GatewayManager.ParseOperatorAnswer("""{"ok": true, "sharedMax": 4}""");

        Assert.Null(error);
        Assert.Null(list);
        Assert.Equal(4, shared);
    }

    [Fact]
    public void An_empty_list_in_an_answer_is_the_server_saying_no_one_is_an_operator()
    {
        var (error, list, _) = GatewayManager.ParseOperatorAnswer("""{"operators": [], "ok": true}""");

        Assert.Null(error);
        Assert.Empty(list!);
    }

    // --- the shared cap: how many shared clients may connect at once ---

    [Theory]
    [InlineData(1, true)]
    [InlineData(4, true)]
    [InlineData(64, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(65, false)]
    [InlineData(1000, false)]
    public void The_shared_count_must_stay_a_small_positive_number(int n, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidSharedMax(n));

    [Fact]
    public void A_shared_cap_answer_reports_the_value_now_in_effect()
    {
        var (error, _, shared) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41"], "sharedMax": 2, "ok": true, "error": null}""");

        Assert.Null(error);
        Assert.Equal(2, shared);
    }

    [Fact]
    public void A_refused_shared_cap_says_why_and_asks_us_to_change_nothing()
    {
        var (error, _, shared) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41"], "sharedMax": 4, "ok": false, "error": "the shared count must stay between 1 and 64"}""");

        Assert.Equal("the shared count must stay between 1 and 64", error);
        Assert.Null(shared); // a refused change reports nothing it is asking us to adopt
    }

    // --- what happens when the server prints something that is not its answer ---

    [Theory]
    [InlineData("Traceback (most recent call last):\n  KeyError: strata")]  // a python error on stdout
    [InlineData("[1, 2]")]                                                   // valid JSON, wrong shape
    [InlineData("null")]
    public void An_answer_that_is_not_the_expected_JSON_object_says_so_with_the_first_line(
        string answer)
    {
        var (error, list, shared) = GatewayManager.ParseOpsAnswer(answer);

        Assert.StartsWith("the gateway command answered something that is not its expected JSON:", error);
        Assert.Contains(answer.Split('\n')[0], error); // what it really printed travels along, trimmed by the parser
        Assert.Null(list);
        Assert.Null(shared);
    }

    [Fact]
    public void An_ok_answer_without_the_shared_field_reports_no_cap_to_adopt()
    {
        // SetSharedMaxAsync turns this into "the answer did not carry the new shared cap." rather
        // than pretending the change took effect.
        var (error, _, shared) = GatewayManager.ParseOpsAnswer("""{"operators": ["192.168.1.41"], "ok": true}""");

        Assert.Null(error);
        Assert.Null(shared);
    }

    [Fact]
    public void An_answer_from_an_older_server_has_no_shared_field_and_still_parses()
    {
        var (error, list, shared) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41", "192.168.1.68"], "ok": true, "error": null}""");

        Assert.Null(error);
        Assert.Equal(new[] { "192.168.1.41", "192.168.1.68" }, list);
        Assert.Null(shared);
    }

    // --- what the answer does to the shown queue table, before the next snapshot confirms it ---

    [Fact]
    public void The_new_cap_moves_the_shared_backend_row_and_nothing_else()
    {
        var queues = new List<GatewayQueue>
        {
            new("gateway_operator (litellm)", Running: 1, Limit: 64, Waiting: 0, Deepest: 0),
            new("gateway_shared (litellm)", Running: 3, Limit: 4, Waiting: 0, Deepest: 1),
        };

        var after = GatewayManager.ApplySharedMax(queues, 2);

        Assert.Equal(4, queues[1].Limit); // the caller's own list is not touched - only the returned one changes
        Assert.Equal(2, after[1].Limit);
        Assert.Equal(64, after[0].Limit); // operators are never capped by this number
        Assert.Equal(3, after[1].Running);
        Assert.Equal(1, after[1].Deepest);
    }

    [Fact]
    public void A_view_without_a_shared_row_just_keeps_what_it_has()
    {
        // No stats yet, or an older snapshot shape: nothing to patch is not an error.
        var after = GatewayManager.ApplySharedMax(new List<GatewayQueue>(), 2);
        Assert.Empty(after);

        var other = new List<GatewayQueue> { new("lan (FRONTEND)", 0, 512, 0, 0) };
        Assert.Equal(512, GatewayManager.ApplySharedMax(other, 2)[0].Limit);
    }
}
