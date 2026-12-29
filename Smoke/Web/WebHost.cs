using System.Text.Json.Serialization;

using Smoke.Git.Core;
using Smoke.Hoster.Core;
using Smoke.Jira.Core;
using Smoke.Turns.Core;

using Smoke.Web.Controllers;
using AutomationService.Data;
using AutomationService.Services;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Smoke.Web;

/// <summary>
/// Embedded ASP.NET Core host that runs inside the Smoke process.
/// Serves the Smoke API and the React SPA from wwwroot.
/// </summary>
public sealed partial class WebHost : IAsyncDisposable
{
    public const int Port = 5253;
    public const string BaseUrl = "http://127.0.0.1:5253";

    private readonly bool _localOnly;
    private WebApplication? _app;
    private CancellationTokenSource? _retryCts;

    /// <param name="localOnly">
    /// Listens on this computer only: no LAN address and no peer discovery. For running the server on its own during
    /// development (together with SMOKE_DATA_ROOT) without announcing it to the network.
    /// </param>
    public WebHost(bool localOnly = false) => _localOnly = localOnly;

    // Smoke-only services plug in here (WebHost.SmokeOnly.cs). SmokePublic has no implementation, so the calls are
    // removed there and this file is the same in both.
    static partial void AddSmokeOnlyServices(IServiceCollection services);
    static partial void WarmSmokeOnlyServices(IServiceProvider services);
    static partial void StopSmokeOnlyServices(IServiceProvider services);

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = "wwwroot"
        });

        builder.Logging.ClearProviders();

        if (_localOnly) builder.WebHost.UseUrls(BaseUrl);
        else builder.WebHost.UseUrls(BaseUrl, "http://0.0.0.0:5253");

        builder.Services.AddSingleton<HosterManager>();
        builder.Services.AddSingleton<JiraManager>();
        builder.Services.AddSingleton<GitManager>();
        builder.Services.AddSingleton<TurnsManager>();
        builder.Services.AddSingleton<Smoke.Search.Services.IInteractiveSearch, Smoke.Search.Services.WebViewSearch>();
        builder.Services.AddSingleton<Smoke.Search.Services.IGoogleSearch>(
            sp => new Smoke.Search.Services.GoogleSearch(sp.GetRequiredService<Smoke.Search.Services.IInteractiveSearch>()));
        builder.Services.AddHostedService<Smoke.Turns.Services.TurnsIndicators>();
        builder.Services.AddSingleton<Smoke.Json.JsonFileStore>();
        builder.Services.AddSingleton<Smoke.Markdown.MarkdownFileStore>();
        var shortcuts = new Smoke.Shortcuts.ShortcutStore();
        var notes = new Smoke.Notes.NotesStore();
        builder.Services.AddSingleton(shortcuts);
        builder.Services.AddSingleton(notes);

        // File plans: named copy/move steps the Files page builds and starts. The runner is one instance, because only
        // one run may be going at a time, and it holds its progress in memory rather than in the store.
        builder.Services.AddSingleton(new Smoke.Files.FilePlanStore());
        builder.Services.AddSingleton<Smoke.Files.FilePlanRunner>();
        builder.Services.AddSingleton<Smoke.Sync.DataSync>();

        // AI gateway dashboard. It reads the server over SSH only when the page asks.
        builder.Services.AddSingleton<Smoke.AiGateway.Services.GatewaySettingsStore>();
        builder.Services.AddSingleton<Smoke.AiGateway.Core.GatewayManager>();

        // Peer messaging on the LAN. The listener and discovery start after the host (see below).
        var peerIdentity = new Smoke.Peers.PeerIdentity();
        var peerRegistry = new Smoke.Peers.PeerRegistry();
        var messageStore = new Smoke.Peers.MessageStore();
        var chat = new Smoke.Peers.ChatFeature(messageStore, peerIdentity, peerRegistry);
        builder.Services.AddSingleton(peerIdentity);
        builder.Services.AddSingleton(peerRegistry);
        builder.Services.AddSingleton(messageStore);
        builder.Services.AddSingleton(chat);
        builder.Services.AddSingleton<Smoke.Peers.IPeerFeature>(chat);
        var game = new Smoke.Peers.GameFeature(peerIdentity, peerRegistry);
        builder.Services.AddSingleton(game);
        builder.Services.AddSingleton<Smoke.Peers.IPeerFeature>(game);

        // ShareIt: one machine offers one item of its data to another, and nothing is added to the receiving machine
        // until somebody there agrees. The modules are the places a shared copy can be written, so sharing another
        // Smoke module through ShareIt means adding one of these three.
        var shareitStore = new Smoke.ShareIt.ShareItStore();
        builder.Services.AddSingleton(shareitStore);
        var shareitModules = new Smoke.ShareIt.ShareModuleRegistry(new Smoke.ShareIt.IShareModule[]
        {
            new Smoke.ShareIt.NotesShareModule(notes),
            new Smoke.ShareIt.ShortcutsShareModule(shortcuts),
            new Smoke.ShareIt.InstallerShareModule(shareitStore),
        });
        builder.Services.AddSingleton(shareitModules);
        var shareit = new Smoke.Peers.ShareItFeature(shareitStore, shareitModules, peerIdentity, peerRegistry);
        builder.Services.AddSingleton(shareit);
        builder.Services.AddSingleton<Smoke.Peers.IPeerFeature>(shareit);
        builder.Services.AddSingleton(sp => new Smoke.Peers.PeerServer(
            sp.GetRequiredService<Smoke.Peers.PeerIdentity>(),
            sp.GetServices<Smoke.Peers.IPeerFeature>(),
            registry: sp.GetRequiredService<Smoke.Peers.PeerRegistry>()));
        builder.Services.AddSingleton<Smoke.Peers.PeerDiscovery>();

        // LAN games, played with the peers above. The browser plays through the SignalR hub on this same port;
        // the loop keeps the network games moving and pushes our status to the peers on the list.
        var stateSignal = new Smoke.Games.Web.StateSignal();
        var gameStore = new Smoke.Games.Web.GameStore(stateSignal);
        builder.Services.AddSingleton(stateSignal);
        builder.Services.AddSingleton(gameStore);
        builder.Services.AddSingleton<Smoke.Games.Solo.SoloService>();
        builder.Services.AddSingleton<Smoke.Games.Solo.SoloBattleService>();
        builder.Services.AddSingleton<Smoke.Games.Solo.SoloFourService>();
        var gamesPeerClient = new Smoke.Games.Lan.SmokePeerClient(peerIdentity);
        builder.Services.AddSingleton(gamesPeerClient);
        builder.Services.AddSingleton<Smoke.Games.Lan.IPeerClient>(gamesPeerClient);
        builder.Services.AddSingleton<Smoke.Games.Lan.IGameAlerts, Smoke.Games.Lan.GameAlerts>();
        builder.Services.AddSingleton<Smoke.Games.Lan.LanService>();
        builder.Services.AddSingleton(sp => new Smoke.Games.Lan.GamesFeature(
            sp.GetRequiredService<Smoke.Games.Lan.LanService>(), peerRegistry, gamesPeerClient));
        builder.Services.AddSingleton<Smoke.Peers.IPeerFeature>(sp => sp.GetRequiredService<Smoke.Games.Lan.GamesFeature>());
        builder.Services.AddHostedService<Smoke.Games.Web.StateBroadcaster>();
        builder.Services.AddHostedService<Smoke.Games.Lan.GamesLoop>();
        // Enums travel as words, so the browser sees "white" and "Easy" rather than a number.
        builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        // LAN file sharing: its own listener on another port, so the Smoke API itself stays on loopback.
        var shareStore = new Smoke.Share.ShareStore();
        builder.Services.AddSingleton(shareStore);
        builder.Services.AddSingleton(new Smoke.Share.ShareServer(shareStore));

        // Automation (scheduler and job engine) runs inside this process.
        var automationDbPath = Smoke.Automation.AutomationDbMigration.GetDbPath();
        Smoke.Automation.AutomationDbMigration.CopyLegacyDbIfNeeded(automationDbPath);
        builder.Services.AddDbContext<AutomationDbContext>(options => options.UseSqlite($"Data Source={automationDbPath}"));
        builder.Services.AddScoped<JobRepository>();
        builder.Services.AddScoped<SessionRepository>();
        builder.Services.AddScoped<TaskExecutor>();
        builder.Services.AddScoped<JobRunner>();
        builder.Services.AddSingleton<NotificationService>();
        builder.Services.AddSingleton<TriggerManager>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<TriggerManager>());
        builder.Services.AddHostedService<LogCleaner>();
        builder.Services.AddHostedService<Smoke.Sync.SyncScheduler>();
        builder.Services.AddHostedService<Smoke.Services.WorkspaceSnapshot>();
        builder.Services.AddHostedService<Smoke.Services.AttentionIndicators>();
        builder.Services.AddSingleton<Smoke.Downloads.DownloadManager>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<Smoke.Downloads.DownloadManager>());
        AddSmokeOnlyServices(builder.Services);

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(ToastController).Assembly)
            .AddApiErrors();

        _app = builder.Build();

        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
            db.Database.EnsureCreated();
            db.EnsureSchemaCompatibility();
        }


        _app.UseDefaultFiles();
        _app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                // Vite emits content-hashed files under /assets; everything else (index.html) must revalidate.
                ctx.Context.Response.Headers.CacheControl =
                    ctx.Context.Request.Path.StartsWithSegments("/assets")
                        ? "public,max-age=31536000,immutable"
                        : "no-cache";
            }
        });
        // Client routes such as /topbar are served by the fallback below, which the static file options do not reach.
        // Without this header WebView2 reuses an old page (and its old bundle) from its HTTP cache.
        _app.Use(async (ctx, next) =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/assets"))
                ctx.Response.Headers.CacheControl = "no-cache";
            await next();
        });
        _app.UseSmokeTokenAuth();
        _app.UseApiErrors();

        // The games hub is local: the token middleware lets a loopback page through and refuses a network POST,
        // so another computer cannot play this computer's games. See SmokeTokenAuthMiddleware.
        _app.MapHub<Smoke.Games.Web.GameHub>("/hub");
        _app.MapControllers();
        _app.MapUnknownApi();
        _app.MapFallbackToFile("index.html");

        await _app.StartAsync();

        // Announce this instance on the LAN only when its peer listener is up; the Messages page shows any error.
        var peerServer = _app.Services.GetRequiredService<Smoke.Peers.PeerServer>();
        if (!_localOnly && await peerServer.StartAsync() is null)
            _app.Services.GetRequiredService<Smoke.Peers.PeerDiscovery>().Start(Smoke.Peers.PeerServer.Port);

        // Resend failed messages once their receiver is online again.
        _retryCts = new CancellationTokenSource();
        _ = _app.Services.GetRequiredService<Smoke.Peers.ChatFeature>().RunRetryLoopAsync(_retryCts.Token);

        // Reopen the share listener if it was left on. A failure is shown by the Share page.
        if (shareStore.ServerOn)
        {
            _ = Task.Run(async () =>
            {
                try { await _app.Services.GetRequiredService<Smoke.Share.ShareServer>().StartAsync(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Share server failed to start: " + ex.Message); }
            });
        }

        // Best-effort background login with any saved Jira credentials, so the Jira section is
        // ready when the UI opens. Failures are silent -- the UI prompts to log in.
        var jira = _app.Services.GetRequiredService<JiraManager>();
        _ = Task.Run(async () =>
        {
            try { await jira.TryAutoLoginAsync(); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Jira auto-login failed: " + ex.Message);
            }
        });

        // Warm the Git section: constructing GitManager builds every saved repo's state
        // (several `git` invocations each), so leaving it to the first /api/git request would
        // make the first navigation to Git visibly slower than later ones.
        _ = Task.Run(() =>
        {
            try { _ = _app.Services.GetRequiredService<GitManager>(); }
            catch { }
            WarmSmokeOnlyServices(_app.Services);
        });
    }


    public void StopHostedApps()
    {
        _app?.Services.GetService<HosterManager>()?.StopAllHosts();
        if (_app is not null) StopSmokeOnlyServices(_app.Services);
        // A file run stopped here keeps what it has already copied. DisposeAsync below gives it a bounded window to
        // notice the cancel and take its .part file away; a hard kill leaves that one file beside the target, and the
        // next run of the step writes over it.
        _app?.Services.GetService<Smoke.Files.FilePlanRunner>()?.CancelIfRunning();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            _retryCts?.Cancel();
            // StopHostedApps cancelled any file run: give it up to five seconds to notice that and take its .part file
            // away, instead of leaving it beside the destination when the process exits. This is off the UI thread -
            // OnExit waits ten seconds for all of DisposeAsync and runs it on a thread-pool thread - so a run that
            // will not stop cannot hold the shutdown.
            if (_app.Services.GetService<Smoke.Files.FilePlanRunner>() is { } fileRun)
            {
                try { await fileRun.UntilFinishedAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("A file run did not stop in time: " + ex.Message); }
            }
            try { await _app.Services.GetRequiredService<Smoke.Share.ShareServer>().DisposeAsync(); } catch { }
            try { await _app.Services.GetRequiredService<Smoke.Peers.PeerDiscovery>().DisposeAsync(); } catch { }
            try { await _app.Services.GetRequiredService<Smoke.Peers.PeerServer>().DisposeAsync(); } catch { }
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }
}
