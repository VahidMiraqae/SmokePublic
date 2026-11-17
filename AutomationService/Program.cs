using System.Runtime.Versioning;
using AutomationService.Data;
using AutomationService.Services;
using Microsoft.EntityFrameworkCore;

[assembly: SupportedOSPlatform("windows")]

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

const string UiCorsPolicy = "AshortUi";
builder.Services.AddCors(options =>
{
    options.AddPolicy(UiCorsPolicy, policy =>
    {
        // The AShort-served SPA (5253) and its Vite dev server (5174).
        policy.WithOrigins(
                "http://127.0.0.1:5253",
                "http://localhost:5253",
                "http://127.0.0.1:5174",
                "http://localhost:5174")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddSwaggerGen(c =>
{
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath)) c.IncludeXmlComments(xmlPath);

    var guidePath = Path.Combine(AppContext.BaseDirectory, "AI-GUIDE.md");
    var description = File.Exists(guidePath) ? File.ReadAllText(guidePath) : "Desktop Automation Manager API";
    c.SwaggerDoc("v1", new() { Title = "Automation Service", Version = "v1", Description = description });
});

var dbPath = Path.Combine(AppContext.BaseDirectory, "automation.db");
builder.Services.AddDbContext<AutomationDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddScoped<JobRepository>();
builder.Services.AddScoped<SessionRepository>();
builder.Services.AddScoped<TaskExecutor>();
builder.Services.AddScoped<JobRunner>();
builder.Services.AddSingleton<NotificationService>();
builder.Services.AddSingleton<LogWriter>();
builder.Services.AddSingleton<TriggerManager>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TriggerManager>());
builder.Services.AddHostedService<LogCleaner>();

builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30);
});

var app = builder.Build();

app.UseCors(UiCorsPolicy);
app.UseTokenAuth();
app.UseSwagger();
app.UseSwaggerUI();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
    db.Database.EnsureCreated();
    db.EnsureSchemaCompatibility();
}

app.MapControllers();

app.Run();
