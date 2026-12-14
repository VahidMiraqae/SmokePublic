namespace Smoke.Search.Models
{
    /// <summary>One search result: the page title, its address and the short text Google shows under it.</summary>
    public sealed class SearchHit
    {
        public string Title { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
    }
}
