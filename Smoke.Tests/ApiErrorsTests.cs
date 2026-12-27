using Smoke.Data;
using Smoke.Web;
using Xunit;

namespace Smoke.Tests;

/// <summary>An uncaught exception reaches the client with a status it can act on: retry, reload, or show the message.</summary>
public sealed class ApiErrorsTests
{
    [Fact]
    public void A_lost_version_race_is_a_conflict()
    {
        Assert.Equal((412, "ERR_CONFLICT"), ApiErrors.Classify(new KvConflictException()));
    }

    [Fact]
    public void An_unreadable_store_is_locked_so_the_client_does_not_retry_it()
    {
        Assert.Equal((423, "ERR_STORE_UNAVAILABLE"), ApiErrors.Classify(new KvUnavailableException("unreadable")));
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NullReferenceException))]
    public void Anything_else_is_a_failure_of_the_server(Type type)
    {
        var ex = (Exception)Activator.CreateInstance(type)!;
        Assert.Equal((500, "ERR_INTERNAL"), ApiErrors.Classify(ex));
    }
}
