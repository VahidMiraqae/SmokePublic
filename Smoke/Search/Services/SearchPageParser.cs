using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Smoke.Search.Models;

namespace Smoke.Search.Services
{
    /// <summary>
    /// Turns what a search page reported into results. The script in GoogleSearch returns one object per
    /// result with its title, link and text, and Google wraps those links in a google.com redirect, so the
    /// page address is taken out of it. Bing's rss answer is read here too, as the fallback.
    /// </summary>
    public static class SearchPageParser
    {
        private const int SnippetChars = 320;

        private static readonly Regex RedirectUrl = new(@"[?&](?:q|url|adurl)=(?<url>[^&]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex AddressText = new(@"https?://\S+", RegexOptions.Compiled);
        private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex RssItem = new(
            @"<item>[\s\S]*?<title>(?<title>[\s\S]*?)</title>[\s\S]*?<link>(?<url>[\s\S]*?)</link>[\s\S]*?<description>(?<snippet>[\s\S]*?)</description>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static IReadOnlyList<SearchHit> FromSearchPage(string json, int count)
        {
            if (string.IsNullOrWhiteSpace(json)) return [];
            try
            {
                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement items = document.RootElement.ValueKind == JsonValueKind.Object
                    ? (document.RootElement.TryGetProperty("items", out JsonElement found) ? found : default)
                    : document.RootElement;
                if (items.ValueKind != JsonValueKind.Array) return [];

                var hits = new List<SearchHit>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement item in items.EnumerateArray())
                {
                    string? url = Clean(Text(Item(item, "url")));
                    if (url is null || !seen.Add(url)) continue;

                    hits.Add(new SearchHit
                    {
                        Title = Text(Item(item, "title")),
                        Url = url,
                        Snippet = Snippet(Item(item, "snippet")),
                    });
                    if (hits.Count >= count) break;
                }

                return hits;
            }
            catch (JsonException)
            {
                return [];
            }
        }

        /// <summary>True when the page reported Google's "sorry" screen, which only a person can answer.</summary>
        public static bool IsCaptcha(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                using JsonDocument page = JsonDocument.Parse(json);
                return page.RootElement.ValueKind == JsonValueKind.Object
                    && page.RootElement.TryGetProperty("captcha", out JsonElement flag)
                    && flag.ValueKind == JsonValueKind.True;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        public static IReadOnlyList<SearchHit> FromBingRss(string rss, int count)
        {
            var hits = new List<SearchHit>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match item in RssItem.Matches(rss))
            {
                string? url = Clean(item.Groups["url"].Value);
                if (url is null || !seen.Add(url)) continue;
                hits.Add(new SearchHit
                {
                    Title = Text(item.Groups["title"].Value),
                    Url = url,
                    Snippet = Snippet(item.Groups["snippet"].Value),
                });
                if (hits.Count >= count) break;
            }

            return hits;
        }

        /// <summary>True when the page gave real results and is not Google's captcha screen.</summary>
        public static bool IsReady(string json) => !IsCaptcha(json) && FromSearchPage(json, 1).Count > 0;

        private static string Item(JsonElement item, string name) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty
                : string.Empty;

        /// <summary>The page address, with the google.com redirect and the html escapes removed.</summary>
        internal static string? Clean(string raw)
        {
            string candidate = WebUtility.HtmlDecode(raw).Trim();

            // Google links go through google.com/goto, /url and /interstitial.
            if (candidate.StartsWith('/'))
            {
                Match redirect = RedirectUrl.Match(candidate);
                if (!redirect.Success) return null;
                candidate = Uri.UnescapeDataString(redirect.Groups["url"].Value);
            }

            if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? parsed)) return null;
            if (!parsed.IsAbsoluteUri || !parsed.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
            if (!parsed.Host.Contains("google.")) return parsed.AbsoluteUri;

            Match inside = RedirectUrl.Match(parsed.Query);
            if (!inside.Success) return null;
            string? target = PageAddress(Uri.UnescapeDataString(inside.Groups["url"].Value));
            // google.com/goto wraps the address in a short-lived token instead of putting it in url=.
            // The token is not decodable here, but the link itself redirects to the page, so it is kept
            // as it is and the search resolves it over http.
            return target ?? (parsed.AbsolutePath.StartsWith("/goto", StringComparison.OrdinalIgnoreCase) ? parsed.AbsoluteUri : null);
        }

        /// <summary>A real page address, or null when the redirect only leads to another google.com page.</summary>
        private static string? PageAddress(string candidate) =>
            Uri.TryCreate(candidate, UriKind.Absolute, out Uri? page) && page.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? page.AbsoluteUri
                : null;

        private static string Text(string value) =>
            Whitespace.Replace(WebUtility.HtmlDecode(Tags.Replace(value, " ")), " ").Trim();

        /// <summary>The text under a title, without the address line the search page repeats there.</summary>
        private static string Snippet(string value) => Cut(Whitespace.Replace(AddressText.Replace(Text(value), " "), " ").Trim());

        private static string Cut(string text) => text.Length > SnippetChars ? text[..SnippetChars] + "…" : text;
    }
}
