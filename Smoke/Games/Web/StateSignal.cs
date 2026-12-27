using System.Threading.Channels;

namespace Smoke.Games.Web;

public sealed record Notice(int Id, string Text);

/// <summary>Lets services say "something changed" without knowing who is listening. Bursts collapse into one update.</summary>
public sealed class StateSignal
{
    private readonly Channel<bool> _state = Single();
    private readonly Channel<bool> _announcements = Single();
    private int _noticeId;

    public string? DiscoveryError { get; set; }
    public Notice? LastNotice { get; private set; }

    public void Notify() => _state.Writer.TryWrite(true);
    public void RequestAnnouncement() => _announcements.Writer.TryWrite(true);
    public void Notice(string text) => LastNotice = new Notice(Interlocked.Increment(ref _noticeId), text);

    public IAsyncEnumerable<bool> Changes(CancellationToken stop) => _state.Reader.ReadAllAsync(stop);

    public async Task WaitForAnnouncementRequestAsync(TimeSpan atMost, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(atMost);
        try { await _announcements.Reader.ReadAsync(timeout.Token); } catch (OperationCanceledException) { }
    }

    private static Channel<bool> Single() =>
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
}
