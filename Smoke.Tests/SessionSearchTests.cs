using System.Data.Common;
using System.Text.Json;
using AutomationService.Controllers;
using AutomationService.Data;
using AutomationService.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Smoke.Tests;

/// <summary>A search in the task output reads that output once, and only as far back as it says.</summary>
public sealed class SessionSearchTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly OutputReads _reads = new();
    private readonly AutomationDbContext _db;
    private readonly SessionRepository _sessions;
    private readonly string _jobId;

    private sealed class OutputReads : DbCommandInterceptor
    {
        public int Count;

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            if (command.CommandText.Contains("\"StdOut\"")) Count++;
            return result;
        }
    }

    public SessionSearchTests()
    {
        _connection.Open();
        _db = new AutomationDbContext(new DbContextOptionsBuilder<AutomationDbContext>().UseSqlite(_connection).AddInterceptors(_reads).Options);
        _db.Database.EnsureCreated();
        _sessions = new SessionRepository(_db);
        _jobId = new JobRepository(_db).CreateJob(new JobDefinition { Name = "a job" });
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private void Run(string id, double daysAgo, string output)
    {
        var at = DateTime.UtcNow.AddDays(-daysAgo).ToString("O");
        _sessions.CreateSession(new SessionRecord { Id = id, JobId = _jobId, TriggerType = "Manual", StartTime = at });
        _sessions.UpdateSession(id, "Success", at, [new() { TaskId = "t", TaskName = "t", StartTime = at, Result = "Success", StdOut = output }]);
    }

    private JsonElement Search(string? q, string? from = null) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(new SessionsController(_sessions).GetAll(null, from, null, null, q, 1, 20)).Value);

    private static string?[] Ids(JsonElement answer) =>
        answer.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("SessionId").GetString()).ToArray();

    [Fact]
    public void A_page_of_matches_and_their_count_come_from_one_pass_over_the_output()
    {
        for (var i = 0; i < 5; i++) Run("match" + i, i, "a needle here");
        Run("other", 0.5, "nothing");
        _reads.Count = 0;

        var page = _sessions.GetSessions(null, null, null, null, "needle", 2, 2, out var total);

        Assert.Equal(5, total);
        Assert.Equal(["match2", "match3"], page.Select(s => s.SessionId));
        Assert.Equal("a job", page[0].JobName);
        Assert.Equal(1, _reads.Count);
    }

    [Fact]
    public void A_search_covers_the_last_days_and_says_so_unless_it_is_given_a_start()
    {
        Run("recent", 1, "needle");
        Run("old", SessionsController.SearchDays + 1, "needle");

        var recent = Search("needle");
        Assert.Equal(["recent"], Ids(recent));
        Assert.Equal(DateTime.UtcNow.AddDays(-SessionsController.SearchDays), recent.GetProperty("searchedFrom").GetDateTime(), TimeSpan.FromMinutes(1));

        var all = Search("needle", "1970-01-01T00:00:00Z");
        Assert.Equal(["recent", "old"], Ids(all));
        Assert.Equal(JsonValueKind.Null, all.GetProperty("searchedFrom").ValueKind);
    }

    [Fact]
    public void The_list_without_a_search_is_not_shortened()
    {
        Run("recent", 1, "x");
        Run("old", SessionsController.SearchDays + 1, "x");

        Assert.Equal(["recent", "old"], Ids(Search(null)));
    }
}
