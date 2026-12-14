using System.Collections.Generic;

namespace Smoke.Search.Models
{
    /// <summary>One search result: the page title, its address and the short text Google shows under it.</summary>
    public sealed class SearchHit
    {
        public string Title { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
    }

    /// <summary>
    /// What a search ended with. CaptchaAsked is true when Google stopped for something only a person
    /// can answer and nothing came back: without it "no results" and "Google wants a human" look the
    /// same to whoever called the tool.
    /// </summary>
    public sealed record SearchOutcome(IReadOnlyList<SearchHit> Hits, bool CaptchaAsked);
}
