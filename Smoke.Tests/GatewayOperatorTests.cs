using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The operator IP list: the IPs a snapshot carries over into the page, the IPs a change is
/// allowed to name, and what the server's answer means. The list itself lives on the server
/// (haproxy's operator file); Smoke only names one IP per change and shows what came back.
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
        var (error, list) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41", "192.168.1.68", "192.168.1.99"], "ok": true, "error": null}""");

        Assert.Null(error);
        Assert.Equal(new[] { "192.168.1.41", "192.168.1.68", "192.168.1.99" }, list);
    }

    [Fact]
    public void A_refused_change_says_why_instead_of_a_bare_failure()
    {
        var (error, list) = GatewayManager.ParseOperatorAnswer(
            """{"operators": ["192.168.1.41"], "ok": false, "error": "at least one operator IP must stay"}""");

        Assert.Equal("at least one operator IP must stay", error);
        Assert.Null(list);
    }

    [Fact]
    public void An_answer_without_ok_is_a_success_and_the_list_is_what_shows()
    {
        var (error, list) = GatewayManager.ParseOperatorAnswer("""{"operators": ["10.0.0.9"]}""");

        Assert.Null(error);
        Assert.Equal(new[] { "10.0.0.9" }, list);
    }
}
