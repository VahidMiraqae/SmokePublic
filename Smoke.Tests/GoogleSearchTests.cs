using System.Linq;
using Smoke.Search.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Reading results out of what the search page reported. The fixtures are the saved output of a real
/// page, so no browser and no network call is needed.
/// </summary>
public sealed class GoogleSearchTests
{
    // Google links go through google.com/url and /goto, so the page address has to come out of them.
    private const string SearchPage = """
        {
          "captcha": false,
          "items": [
            {
              "title": "React Grid: Row Data",
              "url": "https://www.google.com/url?q=https://www.ag-grid.com/react-data-grid/row-data/&amp;sa=U",
              "snippet": "AG Grid https://www.ag-grid.com getRowId gives each row a stable id."
            },
            {
              "title": "ag-grid issues",
              "url": "https://www.google.com/goto?url=https%3A%2F%2Fgithub.com%2Fag-grid%2Fissues%2F1",
              "snippet": "Second result text."
            }
          ]
        }
        """;

    // What the page returns when Google answers with google.com/sorry instead of results.
    private const string CaptchaPage = """
        { "captcha": true, "items": [{ "title": "Why the captcha?", "url": "https://www.google.com/sorry/index", "snippet": "" }] }
        """;

    private const string BingRss = """
        <rss><channel>
          <item><title>AG Grid: Row Data</title><link>https://www.ag-grid.com/react-data-grid/row-data/</link><description>Stable row ids.</description></item>
          <item><title>ag-grid / GitHub</title><link>https://github.com/ag-grid/ag-grid</link><description>Source.</description></item>
        </channel></rss>
        """;

    [Fact]
    public void Titles_and_the_redirect_behind_them_are_unwrapped()
    {
        var hits = SearchPageParser.FromSearchPage(SearchPage, 5);

        Assert.Equal(2, hits.Count);
        Assert.Equal("React Grid: Row Data", hits[0].Title);
        Assert.Equal("https://www.ag-grid.com/react-data-grid/row-data/", hits[0].Url);
        Assert.Equal("https://github.com/ag-grid/issues/1", hits[1].Url);
    }

    [Fact]
    public void Snippet_keeps_the_text_and_drops_the_repeated_address()
    {
        var hits = SearchPageParser.FromSearchPage(SearchPage, 5);

        Assert.Equal("AG Grid getRowId gives each row a stable id.", hits[0].Snippet);
    }

    [Fact]
    public void Links_that_stay_on_google_are_skipped_and_repeats_are_kept_once()
    {
        const string page = """
            { "items": [
              { "title": "Google page", "url": "https://www.google.com/search?q=other", "snippet": "" },
              { "title": "First", "url": "https://example.com/a", "snippet": "" },
              { "title": "Same page again", "url": "https://example.com/a", "snippet": "" }
            ] }
            """;

        var hits = SearchPageParser.FromSearchPage(page, 5);

        Assert.Equal(new[] { "First" }, hits.Select(hit => hit.Title));
    }

    // google.com/goto sometimes carries a short token instead of the address. The token is not
    // readable here, but the link redirects to the page, so it is kept for the search to follow.
    [Fact]
    public void Goto_token_links_are_kept_instead_of_being_dropped()
    {
        const string page = """
            { "items": [
              { "title": "Token result", "url": "https://www.google.com/goto?url=CAESUQHEIkXXZy8ZR3S1uxGa&gsessionid=abc", "snippet": "" }
            ] }
            """;

        var hits = SearchPageParser.FromSearchPage(page, 5);

        Assert.Single(hits);
        Assert.StartsWith("https://www.google.com/goto?url=CAES", hits[0].Url);
    }

    [Fact]
    public void Count_stops_the_results_and_a_missing_page_gives_none()
    {
        Assert.Single(SearchPageParser.FromSearchPage(SearchPage, 1));
        Assert.Empty(SearchPageParser.FromSearchPage("", 5));
        Assert.Empty(SearchPageParser.FromSearchPage("{ not json", 5));
    }

    [Fact]
    public void A_captcha_page_is_reported_so_the_user_can_answer_it()
    {
        Assert.True(SearchPageParser.IsCaptcha(CaptchaPage));
        Assert.False(SearchPageParser.IsCaptcha(SearchPage));
        Assert.False(SearchPageParser.IsCaptcha(""));
    }

    [Fact]
    public void Bing_rss_items_are_read_as_results()
    {
        var hits = SearchPageParser.FromBingRss(BingRss, 5);

        Assert.Equal(2, hits.Count);
        Assert.Equal("AG Grid: Row Data", hits[0].Title);
        Assert.Equal("https://www.ag-grid.com/react-data-grid/row-data/", hits[0].Url);
        Assert.Equal("Stable row ids.", hits[0].Snippet);
    }
}
