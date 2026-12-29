using Smoke.AiGateway.Core;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The strata engine settings: the value whitelist mirrored from the server, and what each strata
/// command's answer means. The mirror exists so a bad value never opens an SSH session just to be
/// refused there - the server validates again, and its answer is the one that counts.
/// </summary>
public sealed class GatewayStrataTests
{
    // --- the whitelist, key by key ---

    [Theory]
    [InlineData("32k", true)]
    [InlineData("64K", true)]      // the context value is case-insensitive, like the server's
    [InlineData("128k", true)]
    [InlineData("256k", true)]
    [InlineData("131072", true)]   // a plain token count, up to 7 digits
    [InlineData("1234567", true)]
    [InlineData("12345678", false)] // 8 digits: over the whitelist
    [InlineData("999k", false)]     // not one of the named sizes
    [InlineData("k32", false)]
    [InlineData("", false)]
    [InlineData(" 32k", false)]     // the command string is built from this: no spaces get through
    public void The_context_value_is_a_named_size_or_a_short_count(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("context", value));

    [Theory]
    [InlineData("1", true)]
    [InlineData("32", true)]
    [InlineData("0", false)]
    [InlineData("33", false)]
    [InlineData("-1", false)]
    [InlineData("4.5", false)]
    [InlineData("abc", false)]
    public void The_parallel_value_is_a_small_whole_number(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("parallel", value));

    [Theory]
    [InlineData("int8", true)]
    [InlineData("q4_0", true)]
    [InlineData("k8v4", true)]
    [InlineData("fp16", true)]
    [InlineData("int4", false)]
    [InlineData("INT8", false)] // only the context value is case-insensitive
    [InlineData("", false)]
    public void The_kv_value_is_one_of_the_four_quantizations(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("kv", value));

    [Theory]
    [InlineData("off", true)]
    [InlineData("on", true)]
    [InlineData("gpu", true)]
    [InlineData("cpu", true)]
    [InlineData("none", false)]
    [InlineData("GPU", false)]
    public void The_vision_value_is_off_on_gpu_or_cpu(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("vision", value));

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", true)]
    [InlineData("maybe", false)]
    [InlineData("ON", false)]
    public void The_thinking_value_is_on_or_off(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("thinking", value));

    [Theory]
    [InlineData("1", true)]
    [InlineData("1048576", true)]
    [InlineData("0", false)]
    [InlineData("1048577", false)]
    [InlineData("12.5", false)]
    [InlineData("abc", false)]
    public void The_kv_resident_value_is_a_whole_number_in_range(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("kv-resident", value));

    [Theory]
    [InlineData("0", true)]
    [InlineData("0,1", true)]
    [InlineData("1,2,3", true)]
    [InlineData("12,3", true)]
    [InlineData("123", false)]      // three digits in one slot
    [InlineData("0,,1", false)]
    [InlineData("0, 1", false)]
    [InlineData("a,1", false)]
    [InlineData("", false)]
    public void The_gpu_value_is_a_comma_separated_list_of_short_numbers(string value, bool ok) =>
        Assert.Equal(ok, GatewayManager.IsValidStrataValue("gpu", value));

    [Fact]
    public void An_unknown_key_is_never_a_valid_value()
    {
        Assert.False(GatewayManager.IsValidStrataKey("foo"));
        Assert.False(GatewayManager.IsValidStrataValue("foo", "32k"));
        Assert.True(GatewayManager.IsValidStrataKey("kv-resident"));
        Assert.True(GatewayManager.IsValidStrataKey("gpu"));
    }

    // --- what a strata show answer means ---

    [Fact]
    public void A_strata_show_answer_carries_the_service_state_and_every_flag()
    {
        var (error, info) = GatewayManager.ParseStrataAnswer(
            """{"service":"active","flags":{"context":"256k","parallel":"8","kv":"int8","vision":"gpu","thinking":"off","kv-resident":"131072","gpu":"0,1"},"ok":true}""");

        Assert.Null(error);
        Assert.Equal("active", info!.Service);
        Assert.Equal("256k", info.Flags.Context);
        Assert.Equal("8", info.Flags.Parallel);
        Assert.Equal("int8", info.Flags.Kv);
        Assert.Equal("gpu", info.Flags.Vision);
        Assert.Equal("off", info.Flags.Thinking);
        Assert.Equal("131072", info.Flags.KvResident); // the server's kv-resident key, in the record's words
        Assert.Equal("0,1", info.Flags.Gpu);
    }

    [Fact]
    public void A_refused_strata_change_says_why_and_carries_nothing_to_adopt()
    {
        var (error, info) = GatewayManager.ParseStrataAnswer(
            """{"service":"active","flags":{},"ok":false,"error":"the strata service is not active"}""");

        Assert.Equal("the strata service is not active", error);
        Assert.Null(info);
    }

    [Fact]
    public void A_strata_show_without_flags_says_so_instead_of_showing_empty_fields()
    {
        var (error, info) = GatewayManager.ParseStrataAnswer("""{"service":"active","ok":true}""");

        Assert.Equal("the strata answer did not carry its flags.", error);
        Assert.Null(info);
    }

    // --- what a strata set answer means ---

    [Fact]
    public void A_strata_set_answer_carries_the_new_flags_and_whether_a_restart_is_needed()
    {
        var (error, flags, needsRestart, note) = GatewayManager.ParseStrataSetAnswer(
            """{"flags":{"context":"128k","parallel":"8","kv":"int8","vision":"off","thinking":"on","kv-resident":"131072","gpu":"0"},"needsRestart":true,"note":"press Restart to apply","ok":true}""");

        Assert.Null(error);
        Assert.Equal("128k", flags!.Context);
        Assert.Equal("on", flags.Thinking);
        Assert.True(needsRestart);
        Assert.Equal("press Restart to apply", note);
    }

    [Fact]
    public void A_set_answer_without_the_restart_flag_reads_as_no_restart_needed()
    {
        var (error, _, needsRestart, _) = GatewayManager.ParseStrataSetAnswer(
            """{"flags":{"context":"32k"},"ok":true}""");

        Assert.Null(error);
        Assert.False(needsRestart);
    }

    // --- what a strata restart answer means ---

    [Fact]
    public void A_restart_answer_says_the_service_is_going_down_and_adds_its_note()
    {
        var (error, restarting, note) = GatewayManager.ParseStrataRestartAnswer(
            """{"restarting":true,"note":"chat is down until the model loads","ok":true}""");

        Assert.Null(error);
        Assert.True(restarting);
        Assert.Equal("chat is down until the model loads", note);
    }

    [Fact]
    public void A_refused_restart_says_why_instead_of_claiming_a_restart()
    {
        var (error, restarting, _) = GatewayManager.ParseStrataRestartAnswer(
            """{"ok":false,"error":"the strata service is not active"}""");

        Assert.Equal("the strata service is not active", error);
        Assert.False(restarting);
    }

    // --- what a strata status answer means ---

    [Fact]
    public void A_status_answer_carries_the_service_and_the_engine_health_report()
    {
        var (error, status) = GatewayManager.ParseStrataStatusAnswer(
            """{"service":"active","loaded":true,"running":2,"state":"busy","busySlots":1,"ok":true}""");

        Assert.Null(error);
        Assert.Equal("active", status!.Service);
        Assert.True(status.Loaded);
        Assert.Equal(2, status.Running);
        Assert.Equal("busy", status.State);
        Assert.Equal(1, status.BusySlots);
    }

    [Fact]
    public void A_status_answer_after_a_restart_reports_the_service_not_yet_loaded()
    {
        var (error, status) = GatewayManager.ParseStrataStatusAnswer(
            """{"service":"activating","loaded":false,"running":0,"state":"loading","busySlots":0,"ok":true}""");

        Assert.Null(error);
        Assert.False(status!.Loaded);
        Assert.Equal("activating", status.Service);
    }

    [Fact]
    public void A_status_answer_from_the_new_engine_reads_null_fields_as_not_reported()
    {
        // The engine since 0.1.94 (the Qwen4 pack) answers /v1/status flat: no live object, no
        // running and no state. The settings script passes those through as null, and reading the
        // answer must not fail - the panel shows the missing fields as missing.
        var (error, status) = GatewayManager.ParseStrataStatusAnswer(
            """{"service":"active","loaded":true,"running":null,"state":null,"busySlots":0,"ok":true}""");

        Assert.Null(error);
        Assert.Equal("active", status!.Service);
        Assert.True(status.Loaded);
        Assert.Equal(0, status.Running);
        Assert.Equal("", status.State);
        Assert.Equal(0, status.BusySlots);
    }

    // --- what happens when the server prints something that is not its answer ---

    [Theory]
    [InlineData("Traceback (most recent call last):\n  KeyError: strata")]
    [InlineData("[1, 2]")]
    [InlineData("null")]
    public void Every_strata_parser_says_so_with_the_first_line(string answer)
    {
        var (error, _, _, _) = GatewayManager.ParseStrataSetAnswer(answer);
        Assert.StartsWith("the gateway command answered something that is not its expected JSON:", error);
        Assert.Contains(answer.Split('\n')[0], error);

        Assert.StartsWith("the gateway command answered something that is not its expected JSON:",
            GatewayManager.ParseStrataAnswer(answer).Error);
        Assert.StartsWith("the gateway command answered something that is not its expected JSON:",
            GatewayManager.ParseStrataRestartAnswer(answer).Error);
        Assert.StartsWith("the gateway command answered something that is not its expected JSON:",
            GatewayManager.ParseStrataStatusAnswer(answer).Error);
    }
}
