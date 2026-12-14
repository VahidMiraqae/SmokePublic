using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Smoke.Search.Services
{
    public interface IInteractiveSearch
    {
        /// <summary>Loads the page in Smoke's own (hidden unless asked) window and reads the script
        /// result from it. showWindow only brings the window on screen; a captcha shows it by itself.</summary>
        Task<string> ReadAsync(string url, string script, TimeSpan budget, bool showWindow = false, CancellationToken cancellation = default);
    }

    /// <summary>
    /// Drives Smoke's search window from the interface thread. The window is normally parked off
    /// screen and invisible; it is only shown for a captcha or when the caller asked to see it.
    /// Only one search window is kept; the next search reuses it and its cookies, and the user
    /// closing it only hides it, so results and the browser session survive.
    /// </summary>
    public sealed class WebViewSearch : IInteractiveSearch
    {
        private readonly SemaphoreSlim _single = new(1, 1);
        private SearchWindow? _window;

        public async Task<string> ReadAsync(string url, string script, TimeSpan budget, bool showWindow = false, CancellationToken cancellation = default)
        {
            System.Windows.Application? app = System.Windows.Application.Current;
            if (app is null) return string.Empty; // the tests and the console have no window to show

            await _single.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                await app.Dispatcher.InvokeAsync(() =>
                {
                    _window ??= new SearchWindow();
                    // An off-screen Show() is what starts WebView2; the person still sees nothing.
                    if (!_window.IsVisible) _window.Show();
                });

                return await _window!.ReadAsync(url, script, budget, showWindow, cancellation).ConfigureAwait(false);
            }
            finally
            {
                _single.Release();
            }
        }
    }
}
