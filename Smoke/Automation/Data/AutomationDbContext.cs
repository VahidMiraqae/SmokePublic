using System.Text.Json;
using AutomationService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AutomationService.Data;

public class AutomationDbContext : DbContext
{
    public DbSet<JobEntity> Jobs { get; set; } = null!;
    public DbSet<TaskEntity> Tasks { get; set; } = null!;
    public DbSet<TaskGroupEntity> Groups { get; set; } = null!;
    public DbSet<TriggerEntity> Triggers { get; set; } = null!;
    public DbSet<SessionEntity> Sessions { get; set; } = null!;
    public DbSet<TaskLogEntity> TaskLogs { get; set; } = null!;
    public DbSet<SettingEntity> Settings { get; set; } = null!;

    public AutomationDbContext(DbContextOptions<AutomationDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Job
        model.Entity<JobEntity>(e =>
        {
            e.ToTable("Job");
            e.HasKey(j => j.Id);
            e.Property(j => j.Name).IsRequired();
            e.Property(j => j.Enabled).HasDefaultValue(true);
            e.Property(j => j.NotificationOnSuccess).HasDefaultValue(false);
            e.Property(j => j.NotificationOnFailure).HasDefaultValue(true);
            e.Property(j => j.NotificationThrottleSeconds);
            e.Property(j => j.NotificationSuccessText);
            e.Property(j => j.NotificationFailureText);
            e.Property(j => j.NotificationWriteToEventLog).HasDefaultValue(false);
        });

        // Task
        model.Entity<TaskEntity>(e =>
        {
            e.ToTable("Task");
            e.HasKey(t => t.Id);
            e.Property(t => t.OrderIndex).IsRequired();
            e.Property(t => t.Name).IsRequired();
            e.Property(t => t.Type).IsRequired();
            e.Property(t => t.ConfigJson).IsRequired().HasConversion(new JsonStringConverter<TaskConfig>());
            e.Property(t => t.IsCritical).HasDefaultValue(true);
            e.Property(t => t.TimeoutSeconds).HasDefaultValue(0);
            e.Property(t => t.RetryMaxAttempts).HasDefaultValue(0);
            e.Property(t => t.RetryDelaySeconds).HasDefaultValue(0);
            e.HasOne<TaskGroupEntity>().WithMany().HasForeignKey(t => t.GroupId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<JobEntity>().WithMany().HasForeignKey(t => t.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        // Group
        model.Entity<TaskGroupEntity>(e =>
        {
            e.ToTable("Group");
            e.HasKey(g => g.Id);
            e.Property(g => g.ExecutionMode).IsRequired();
            e.Property(g => g.FailureBehavior).IsRequired();
            e.HasOne<JobEntity>().WithMany().HasForeignKey(g => g.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        // Trigger
        model.Entity<TriggerEntity>(e =>
        {
            e.ToTable("Trigger");
            e.HasKey(t => t.Id);
            e.Property(t => t.Type).IsRequired();
            e.Property(t => t.ConfigJson).IsRequired().HasConversion(new JsonStringConverter<TriggerConfig>());
            e.HasIndex(t => new { t.ChainedJobId, t.ChainedResult }).HasDatabaseName("IX_Trigger_ChainedJobId_ChainedResult");
            e.HasOne<JobEntity>().WithMany().HasForeignKey(t => t.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        // Session
        model.Entity<SessionEntity>(e =>
        {
            e.ToTable("Session");
            e.HasKey(s => s.Id);
            e.Property(s => s.StartTime).IsRequired();
            e.Property(s => s.TriggerType).IsRequired();
            e.HasOne<JobEntity>().WithMany().HasForeignKey(s => s.JobId).OnDelete(DeleteBehavior.Cascade);
        });

        // TaskLog
        model.Entity<TaskLogEntity>(e =>
        {
            e.ToTable("TaskLog");
            e.HasKey(t => t.Id);
            e.Property(t => t.TaskId).IsRequired();
            e.Property(t => t.TaskName).IsRequired();
            e.Property(t => t.StartTime).IsRequired();
            e.Property(t => t.OrderInSession).IsRequired();
            e.HasIndex(t => t.SessionId).HasDatabaseName("IX_TaskLog_SessionId");
            e.HasOne<SessionEntity>().WithMany().HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        // Settings
        model.Entity<SettingEntity>(e =>
        {
            e.ToTable("Settings");
            e.HasKey(s => s.Key);
        });
    }

    public void EnsureSchemaCompatibility()
    {
        var connection = Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();

        var columnNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(\"Job\");";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                columnNames.Add(reader.GetString(reader.GetOrdinal("name")));
        }

        if (!columnNames.Contains("NotificationSuccessText"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Job\" ADD COLUMN \"NotificationSuccessText\" TEXT NULL;");

        if (!columnNames.Contains("NotificationFailureText"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Job\" ADD COLUMN \"NotificationFailureText\" TEXT NULL;");

        if (!columnNames.Contains("LastRunStatus"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Job\" ADD COLUMN \"LastRunStatus\" TEXT NULL;");

        if (!columnNames.Contains("LastRunAt"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Job\" ADD COLUMN \"LastRunAt\" TEXT NULL;");

        if (!columnNames.Contains("DeleteAfterRun"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Job\" ADD COLUMN \"DeleteAfterRun\" INTEGER NOT NULL DEFAULT 0;");

        // Backfill once: jobs with sessions but no stored last run (same rule as the old grouped query: newest StartTime wins).
        Database.ExecuteSqlRaw($"UPDATE \"Job\" {JobLastRunSet} WHERE \"LastRunAt\" IS NULL AND EXISTS (SELECT 1 FROM \"Session\" s WHERE s.\"JobId\" = \"Job\".\"Id\");");

        columnNames.Clear();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(\"Trigger\");";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                columnNames.Add(reader.GetString(reader.GetOrdinal("name")));
        }

        if (!columnNames.Contains("ChainedJobId"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Trigger\" ADD COLUMN \"ChainedJobId\" TEXT NULL;");

        if (!columnNames.Contains("ChainedResult"))
            Database.ExecuteSqlRaw("ALTER TABLE \"Trigger\" ADD COLUMN \"ChainedResult\" TEXT NULL;");

        // Backfill once from ConfigJson for chained triggers that have no column values yet.
        var unbackfilled = Triggers.Where(t => t.Type == "Chained" && t.ChainedJobId == null).ToList();
        if (unbackfilled.Count > 0)
        {
            foreach (var trigger in unbackfilled)
            {
                trigger.ChainedJobId = trigger.ConfigJson?.ChainedJobId;
                trigger.ChainedResult = trigger.ConfigJson?.ChainedOnResult;
            }
            SaveChanges();
        }

        Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Trigger_ChainedJobId_ChainedResult\" ON \"Trigger\" (\"ChainedJobId\", \"ChainedResult\");");
        Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_TaskLog_SessionId\" ON \"TaskLog\" (\"SessionId\");");
    }

    /// <summary>SET clause that copies the newest session's StartTime and Result onto a Job row.</summary>
    internal const string JobLastRunSet =
        "SET \"LastRunAt\" = (SELECT s.\"StartTime\" FROM \"Session\" s WHERE s.\"JobId\" = \"Job\".\"Id\" ORDER BY s.\"StartTime\" DESC LIMIT 1), " +
        "\"LastRunStatus\" = (SELECT s.\"Result\" FROM \"Session\" s WHERE s.\"JobId\" = \"Job\".\"Id\" ORDER BY s.\"StartTime\" DESC LIMIT 1)";

    private class JsonStringConverter<T> : ValueConverter<T, string>
    {
        public JsonStringConverter()
            : base(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<T>(v, (JsonSerializerOptions?)null) ?? Activator.CreateInstance<T>())
        { }
    }
}

// EF Core entity classes (internal, map to DB schema)

public class JobEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool NotificationOnSuccess { get; set; } = false;
    public bool NotificationOnFailure { get; set; } = true;
    public int NotificationThrottleSeconds { get; set; } = 300;
    public string? NotificationSuccessText { get; set; }
    public string? NotificationFailureText { get; set; }
    public bool NotificationWriteToEventLog { get; set; } = false;
    public string? LastRunStatus { get; set; }
    public string? LastRunAt { get; set; }
    public bool DeleteAfterRun { get; set; } = false;
}

public class TaskEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string JobId { get; set; } = string.Empty;
    public int OrderIndex { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "RunCommand";
    public TaskConfig ConfigJson { get; set; } = new();
    public bool IsCritical { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 0;
    public int RetryMaxAttempts { get; set; } = 0;
    public int RetryDelaySeconds { get; set; } = 0;
    public string? GroupId { get; set; }
    public int? OrderInGroup { get; set; }
}

public class TaskGroupEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string JobId { get; set; } = string.Empty;
    public string ExecutionMode { get; set; } = "Sequential";
    public string FailureBehavior { get; set; } = "FailFast";
}

public class TriggerEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string JobId { get; set; } = string.Empty;
    public string Type { get; set; } = "Manual";
    public TriggerConfig ConfigJson { get; set; } = new();
    public string? ChainedJobId { get; set; }
    public string? ChainedResult { get; set; }
}

public class SessionEntity
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string JobId { get; set; } = string.Empty;
    public string StartTime { get; set; } = DateTime.UtcNow.ToString("O");
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public string TriggerType { get; set; } = string.Empty;
    public string? TriggerConfig { get; set; }
}

public class TaskLogEntity
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string TaskId { get; set; } = string.Empty;
    public string TaskName { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public int? ExitCode { get; set; }
    public string? StdOut { get; set; }
    public string? StdErr { get; set; }
    public int OrderInSession { get; set; }
}

public class SettingEntity
{
    public string Key { get; set; } = string.Empty;
    public string? Value { get; set; }
}
