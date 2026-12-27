using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutomationService.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// A database left behind by an older automation service. <c>EnsureCreated</c> only builds anything when the file does
/// not exist, so what an upgrade has to do is add the columns and tables the model has grown and fill in the values
/// that used to live somewhere else. That work used to run in full on every start and remembered nothing; it is now
/// done once per database, and the shape it reached is written in the database itself.
/// </summary>
public sealed class AutomationSchemaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smoke-autoschema-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "automation.db");

    public AutomationSchemaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private AutomationDbContext Db() => new(new DbContextOptionsBuilder<AutomationDbContext>()
        .UseSqlite($"Data Source={DbPath}").Options);

    private void Raw(string sql)
    {
        using var c = new SqliteConnection($"Data Source={DbPath};Pooling=false");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private List<string> Names(string sql)
    {
        using var c = new SqliteConnection($"Data Source={DbPath};Pooling=false");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var found = new List<string>();
        while (r.Read()) found.Add(r.GetString(0));
        return found;
    }

    private int Version()
    {
        using var c = new SqliteConnection($"Data Source={DbPath};Pooling=false");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Every table and column the model reads, as the database holds it.</summary>
    private static Dictionary<string, List<string>> ModelShape(AutomationDbContext db) => db.Model.GetEntityTypes()
        .ToDictionary(e => e.GetTableName()!, e => e.GetProperties().Select(p => p.Name).ToList());

    /// <summary>The columns a table holds. <c>PRAGMA table_info</c> names them in a column called "name", not first.</summary>
    private List<string> ColumnNames(string table)
    {
        using var c = new SqliteConnection($"Data Source={DbPath};Pooling=false");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
        using var r = cmd.ExecuteReader();
        var found = new List<string>();
        while (r.Read()) found.Add(r.GetString(r.GetOrdinal("name")));
        return found;
    }

    /// <summary>Fails when the database on disk does not have a table or a column the model reads - the state in which
    /// every automation page errors with "no such column".</summary>
    private void AssertModelShapeIsThere()
    {
        using var db = Db();
        foreach (var (table, columns) in ModelShape(db))
        {
            Assert.Contains(table, Names("SELECT name FROM sqlite_master WHERE type='table';"));
            var present = ColumnNames(table);
            foreach (var column in columns)
                Assert.Contains(column, present);
        }
    }

    /// <summary>The tables every version of the service wrote, in the shape the old one wrote them: a Job without the
    /// last-run pair or <c>DeleteAfterRun</c>, a Trigger whose chained target still lived only inside its config.</summary>
    private const string CommonOldTables = """
        CREATE TABLE "Job" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Job" PRIMARY KEY,
            "Name" TEXT NOT NULL,
            "Enabled" INTEGER NOT NULL DEFAULT 1,
            "NotificationOnSuccess" INTEGER NOT NULL DEFAULT 0,
            "NotificationOnFailure" INTEGER NOT NULL DEFAULT 1,
            "NotificationThrottleSeconds" INTEGER NOT NULL,
            "NotificationSuccessText" TEXT NULL,
            "NotificationFailureText" TEXT NULL,
            "NotificationWriteToEventLog" INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE "Session" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Session" PRIMARY KEY,
            "JobId" TEXT NOT NULL,
            "StartTime" TEXT NOT NULL,
            "EndTime" TEXT NULL,
            "Result" TEXT NULL,
            "TriggerType" TEXT NOT NULL,
            "TriggerConfig" TEXT NULL);
        CREATE TABLE "Trigger" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Trigger" PRIMARY KEY,
            "JobId" TEXT NOT NULL,
            "Type" TEXT NOT NULL,
            "ConfigJson" TEXT NOT NULL);
        INSERT INTO "Job" VALUES ('job-one','a job',1,0,1,300,NULL,NULL,0);
        INSERT INTO "Session" VALUES ('s-old','job-one','2026-12-01T00:00:00.0000000+00:00',NULL,'Failure','Manual',NULL);
        INSERT INTO "Session" VALUES ('s-new','job-one','2026-12-10T00:00:00.0000000+00:00',NULL,'Success','Manual',NULL);
        INSERT INTO "Trigger" VALUES ('t-one','job-one','Chained','{"ChainedJobId":"job-two","ChainedOnResult":"Success"}');
        """;

    private void WriteOldDatabase() => Raw(CommonOldTables);

    /// <summary>A database of the shape the old service left on this machine: it has all its tables but is missing the
    /// columns added since, and the values those columns hold used to be computed from other rows.</summary>
    [Fact]
    public void An_older_database_is_brought_up_to_the_shape_this_build_reads()
    {
        WriteOldDatabase();

        using (var db = Db())
            db.EnsureSchemaCompatibility();

        Assert.Equal(AutomationDbContext.SchemaVersion, Version());
        AssertModelShapeIsThere();

        using var db2 = Db();
        // The chained target moved out of the config into its own columns, so a chained trigger is found by an indexed
        // query instead of by parsing every config.
        var chained = db2.Triggers.Single(t => t.Id == "t-one");
        Assert.Equal("job-two", chained.ChainedJobId);
        Assert.Equal("Success", chained.ChainedResult);

        // The last run came from the sessions; the newest one wins.
        var job = db2.Jobs.Single(j => j.Id == "job-one");
        Assert.NotNull(job.LastRunAt);
        Assert.Equal("2026-12-10", job.LastRunAt!.Substring(0, 10));
        Assert.Equal("Success", job.LastRunStatus);
    }

    /// <summary>A database that is missing tables entirely is repaired too: the tables come from the model before the
    /// columns are probed, so a probe never runs against a table that is not there.</summary>
    [Fact]
    public void A_database_missing_whole_tables_gets_them_from_the_model()
    {
        // Job/Session/Trigger only: no Task, Group, Settings or TaskLog, and the indexes those tables carry.
        Raw(CommonOldTables);

        using (var db = Db())
            db.EnsureSchemaCompatibility();

        foreach (var table in new[] { "Task", "Group", "Settings", "TaskLog" })
            Assert.Contains(table, Names("SELECT name FROM sqlite_master WHERE type='table';"));

        var indexes = Names("SELECT name FROM sqlite_master WHERE type='index' AND name LIKE 'IX_%';");
        Assert.Contains("IX_TaskLog_SessionId", indexes);
        Assert.Contains("IX_Trigger_ChainedJobId_ChainedResult", indexes);

        AssertModelShapeIsThere();

        // And the database is usable afterwards, which is the point.
        using var db2 = Db();
        db2.Groups.Add(new TaskGroupEntity { Id = "group-one", JobId = "job-one" });
        db2.Tasks.Add(new TaskEntity { Id = "task-one", JobId = "job-one", Name = "a task", OrderIndex = 0, GroupId = "group-one" });
        db2.TaskLogs.Add(new TaskLogEntity
        {
            SessionId = "s-new", TaskId = "task-one", TaskName = "a task",
            StartTime = "2026-12-10T00:00:00.0000000+00:00", OrderInSession = 0, StdOut = "hi"
        });
        db2.SaveChanges();

        Assert.Equal("hi", db2.TaskLogs.Single(l => l.TaskId == "task-one").StdOut);
        Assert.Equal("group-one", db2.Tasks.Single(t => t.Id == "task-one").GroupId);
    }

    /// <summary>The upgrade is a one-time job per database. Reopening must not write the last run back from the
    /// sessions, which is what the old unconditional statement did on every start.</summary>
    [Fact]
    public void The_upgrade_runs_once_and_the_next_open_leaves_the_data_alone()
    {
        WriteOldDatabase();

        using (var db = Db())
            db.EnsureSchemaCompatibility();

        using (var db = Db())
            Assert.NotNull(db.Jobs.Single(j => j.Id == "job-one").LastRunAt); // the first open filled it in

        // A job that has no recorded last run any more keeps it that way: the sessions are still there, and a second
        // start must not decide otherwise.
        Raw("""UPDATE "Job" SET "LastRunAt" = NULL, "LastRunStatus" = NULL WHERE "Id" = 'job-one';""");

        using (var db = Db())
            db.EnsureSchemaCompatibility();

        Assert.Equal(AutomationDbContext.SchemaVersion, Version());
        using (var db = Db())
        {
            var job = db.Jobs.Single(j => j.Id == "job-one");
            Assert.Null(job.LastRunAt);
            Assert.Null(job.LastRunStatus);
        }
    }

    /// <summary>A database this build wrote goes through the same call without being changed, and its next start does
    /// not re-derive anything from other rows.</summary>
    [Fact]
    public void A_database_this_build_wrote_is_left_as_it_is()
    {
        using (var db = Db())
        {
            db.Database.EnsureCreated();
            db.Jobs.Add(new JobEntity { Id = "job-one", Name = "a job" });
            // A session, so the last-run backfill would have something to write if it ran again.
            db.Sessions.Add(new SessionEntity { Id = "s-one", JobId = "job-one", StartTime = "2026-12-10T00:00:00.0000000+00:00", Result = "Success", TriggerType = "Manual" });
            db.SaveChanges();
        }

        using (var db = Db())
            db.EnsureSchemaCompatibility(); // the first pass stamps the version

        Raw("""UPDATE "Job" SET "LastRunAt" = NULL, "LastRunStatus" = NULL WHERE "Id" = 'job-one';""");

        using (var db = Db())
            db.EnsureSchemaCompatibility(); // the second pass must do nothing

        using (var db = Db())
        {
            var job = db.Jobs.Single(j => j.Id == "job-one");
            Assert.Null(job.LastRunAt);
            Assert.Null(job.LastRunStatus);
        }

        Assert.Equal(AutomationDbContext.SchemaVersion, Version());
        AssertModelShapeIsThere();
    }
}
