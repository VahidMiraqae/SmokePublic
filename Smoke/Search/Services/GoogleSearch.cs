using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Search.Models;

namespace Smoke.Search.Services
{
    public interface IGoogleSearch
    {
        /// <summary>showWindow only controls the visible window: the search and its results are the
        /// same without it, and a captcha shows the window by itself. The answer says whether Google
        /// stopped for a captcha, so a caller can tell "nothing found" from "a person is needed".</summary>
        Task<SearchOutcome> SearchAsync(string query, int count, bool showWindow = false, CancellationToken cancellation = default);
    }

    /// <summary>
    /// Google search without an API key. The result page loads in Smoke's own window, which is
    /// normally invisible (parked off screen) and only shown for a captcha or when the caller
    /// asked for it; a fully hidden local browser is the fallback, and Bing's rss answer the
    /// last resort — none of them needs a key.
    /// </summary>
    public sealed class GoogleSearch : IGoogleSearch
    {
        // A normal user agent is part of what keeps Google from answering with a captcha page.
        internal const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        private const int MaxCount = 10;
        private static readonly TimeSpan PageBudget = TimeSpan.FromSeconds(35);

        // How long a captcha in Smoke's own window is waited for, so the person has time to answer it.
        private static readonly TimeSpan AnswerBudget = TimeSpan.FromMinutes(2);
        // When nobody said they would answer one, a captcha is not worth an MCP call held open for two
        // minutes: the window still opens, and the person gets a minute to answer it before the search
        // moves on to the fallbacks.
        private static readonly TimeSpan UnattendedCaptchaBudget = TimeSpan.FromSeconds(60);
        private static readonly HttpClient BingClient = new() { Timeout = TimeSpan.FromSeconds(15) };
        // For google.com/goto links: the redirect is the answer, it must not be followed.
        private static readonly HttpClient RedirectClient = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };

        private readonly IInteractiveSearch? _interactive;

        public GoogleSearch()
        {
        }

        public GoogleSearch(IInteractiveSearch interactive) => _interactive = interactive;

        // Runs in the opened page: collects one object per result. The wait for the page to have results
        // happens before this runs (the wait loop in SearchWindow, the poll in BrowserPage), so the script
        // itself is synchronous: WebView2's ExecuteScriptAsync does not wait for a returned promise.
        // Some pages wrap result links in a google.com/goto token; those stay as they are and the
        // search resolves them over http afterwards (SearchPageParser keeps them for that).
        private const string ResultsScript = """
            (() => {
              const items = [];
              for (const heading of document.querySelectorAll('#search h3, #rhs h3, div.g h3')) {
                const link = heading.closest('a[href]');
                if (!link || !heading.innerText.trim()) continue;
                const block = link.closest('div.g, li.g, div.s') || link.parentElement || link;
                items.push({ title: heading.innerText, url: link.href, snippet: block.innerText });
                if (items.length >= 12) break;
              }
              const page = `${location.pathname} ${document.title}`;
              const sorry = location.pathname.startsWith('/sorry') ||
                (items.length === 0 && /unusual traffic|not a robot|captcha/i.test((document.body && document.body.innerText || '').slice(0, 4000)));
              return JSON.stringify({ captcha: sorry, items });
            })()
            """;

        public async Task<SearchOutcome> SearchAsync(string query, int count, bool showWindow = false, CancellationToken cancellation = default)
        {
            int wanted = Math.Clamp(count, 1, MaxCount);
            string address = GoogleUrl(query, wanted);
            bool captchaAsked = false;

            // The page lives in Smoke's own window and the results are read from it, but the window
            // is only shown when the caller asked to see it or when a captcha needs an answer. An
            // empty answer means WebView2 is not usable and the hidden browser takes over.
            if (_interactive is not null)
            {
                string shown = await _interactive.ReadAsync(address, ResultsScript,
                    showWindow ? AnswerBudget : UnattendedCaptchaBudget, showWindow, cancellation).ConfigureAwait(false);
                captchaAsked |= SearchPageParser.IsCaptcha(shown);
                IReadOnlyList<SearchHit> shownHits = SearchPageParser.FromSearchPage(shown, wanted);
                if (shownHits.Count > 0) return new SearchOutcome(await ResolveGotoAsync(shownHits, cancellation).ConfigureAwait(false), false);
            }

            string json = await BrowserPage.EvaluateAsync(address, "/search", ResultsScript, PageBudget, cancellation).ConfigureAwait(false);
            captchaAsked |= SearchPageParser.IsCaptcha(json);
            IReadOnlyList<SearchHit> hits = SearchPageParser.FromSearchPage(json, wanted);
            if (hits.Count > 0) return new SearchOutcome(await ResolveGotoAsync(hits, cancellation).ConfigureAwait(false), false);

            IReadOnlyList<SearchHit> fallback = await FromBingAsync(query, wanted, cancellation).ConfigureAwait(false);
            return new SearchOutcome(fallback, captchaAsked && fallback.Count == 0);
        }

        /// <summary>
        /// Turns the short-lived google.com/goto links some result pages use into the pages they
        /// redirect to. A link that does not answer keeps its google address: it still opens the page.
        /// </summary>
        private static async Task<IReadOnlyList<SearchHit>> ResolveGotoAsync(IReadOnlyList<SearchHit> hits, CancellationToken cancellation)
        {
            foreach (SearchHit hit in hits)
            {
                if (!hit.Url.Contains("google.", StringComparison.OrdinalIgnoreCase) || !hit.Url.Contains("/goto", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, hit.Url);
                    request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                    using HttpResponseMessage response = await RedirectClient.SendAsync(request, cancellation).ConfigureAwait(false);
                    if (response.Headers.Location is Uri location && location.IsAbsoluteUri)
                        hit.Url = location.AbsoluteUri;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or UriFormatException)
                {
                    // The google link still opens the page; keep it when the token cannot be followed.
                }
            }
            return hits;
        }

        private static string GoogleUrl(string query, int count) =>
            $"https://www.google.com/search?q={Uri.EscapeDataString(query)}&hl=en&gl=us&num={Math.Clamp(count, 1, MaxCount)}";

        private static async Task<IReadOnlyList<SearchHit>> FromBingAsync(string query, int count, CancellationToken cancellation)
        {
            string address = $"https://www.bing.com/search?q={Uri.EscapeDataString(query)}&format=rss&count=10&mkt=en-US";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, address);
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using HttpResponseMessage response = await BingClient.SendAsync(request, cancellation).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return [];
                return SearchPageParser.FromBingRss(await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false), count);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return [];
            }
        }
    }
}
