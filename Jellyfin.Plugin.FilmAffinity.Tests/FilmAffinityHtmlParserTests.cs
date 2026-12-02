using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Jellyfin.Plugin.FilmAffinity.Tests.Fixtures;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class FilmAffinityHtmlParserTests
{
    private readonly FilmAffinityHtmlParser _parser = new();

    [Fact]
    public void ParseFilmPage_SpanishPage_ExtractsRatingVotesTitleOriginalTitleAndYear()
    {
        var details = _parser.ParseFilmPage(FilmAffinityFixtures.SpanishFilmPage);

        Assert.NotNull(details);
        Assert.Equal("123456", details!.FilmAffinityId);
        Assert.Equal("El padrino", details.Title);
        Assert.Equal("The Godfather", details.OriginalTitle);
        Assert.Equal(1972, details.Year);
        Assert.NotNull(details.Rating);
        Assert.Equal(8.4f, details.Rating!.Value, 3);
        Assert.Equal(145620, details.VoteCount);
        Assert.False(details.IsSeries);
        Assert.Equal("https://pics.filmaffinity.com/padrino.jpg", details.ThumbnailUrl);
    }

    [Fact]
    public void ParseFilmPage_EnglishPage_SupportsDotDecimalAndCommaThousands()
    {
        var details = _parser.ParseFilmPage(FilmAffinityFixtures.EnglishFilmPage);

        Assert.NotNull(details);
        Assert.Equal("654321", details!.FilmAffinityId);
        Assert.Equal(8.4f, details.Rating!.Value, 3);
        Assert.Equal(145620, details.VoteCount);
        Assert.Equal(1972, details.Year);
        Assert.Equal("The Godfather", details.OriginalTitle);
    }

    [Fact]
    public void ParseFilmPage_MissingRating_ReturnsNullRatingAndZeroVotes()
    {
        var details = _parser.ParseFilmPage(FilmAffinityFixtures.FilmPageWithoutRating);

        Assert.NotNull(details);
        Assert.Null(details!.Rating);
        Assert.Equal(0, details.VoteCount);
        Assert.Equal("777777", details.FilmAffinityId);
    }

    [Theory]
    [InlineData("11,2")]
    [InlineData("-3,0")]
    [InlineData("abc")]
    [InlineData("-")]
    [InlineData("")]
    public void ParseFilmPage_InvalidRating_ReturnsNullRating(string ratingHtml)
    {
        var html = $"""
            <html>
            <head><link rel="canonical" href="https://www.filmaffinity.com/es/film999999.html" /></head>
            <body>
                <h1 id="main-title">Prueba</h1>
                <div id="movie-rat-avg">{ratingHtml}</div>
                <div id="movie-count-rat">10</div>
            </body>
            </html>
            """;

        var details = _parser.ParseFilmPage(html);

        Assert.NotNull(details);
        Assert.Null(details!.Rating);
    }

    [Fact]
    public void ParseFilmPage_OutOfRangePrimaryRating_FallsBackToValidSecondaryRating()
    {
        var html = """
            <html>
            <head><link rel="canonical" href="https://www.filmaffinity.com/es/film123123.html" /></head>
            <body>
                <h1 id="main-title">Prueba</h1>
                <div id="movie-rat-avg">12,5</div>
                <span itemprop="ratingValue" content="7,1">7,1</span>
            </body>
            </html>
            """;

        var details = _parser.ParseFilmPage(html);

        Assert.NotNull(details);
        Assert.Equal(7.1f, details!.Rating!.Value, 3);
    }

    [Theory]
    [InlineData(FilmAffinityFixtures.SeriesPage)]
    [InlineData(FilmAffinityFixtures.MiniSeriesPage)]
    public void ParseFilmPage_SeriesMarkers_DetectsSeries(string html)
    {
        var details = _parser.ParseFilmPage(html);

        Assert.NotNull(details);
        Assert.True(details!.IsSeries);
        Assert.NotNull(details.Rating);
    }

    [Fact]
    public void ParseFilmPage_JsonLdOnly_ExtractsSeriesRatingVotesAndYear()
    {
        var details = _parser.ParseFilmPage(FilmAffinityFixtures.JsonLdSeriesPage, "987654");

        Assert.NotNull(details);
        Assert.Equal("987654", details!.FilmAffinityId);
        Assert.Equal("Chernobyl", details.Title);
        Assert.True(details.IsSeries);
        Assert.Equal(9.3f, details.Rating!.Value, 3);
        Assert.Equal(50000, details.VoteCount);
        Assert.Equal(2019, details.Year);
    }

    [Fact]
    public void ParseSearchResults_ParsesCardsShortFilmsSeriesAndThumbnails()
    {
        var results = _parser.ParseSearchResults(FilmAffinityFixtures.SearchResultsPage);

        Assert.Equal(3, results.Count);

        Assert.Equal("111111", results[0].FilmAffinityId);
        Assert.Equal("El padrino", results[0].CleanTitle);
        Assert.Equal(1972, results[0].Year);
        Assert.Equal("https://pics.filmaffinity.com/padrino.jpg", results[0].ThumbnailUrl);
        Assert.False(results[0].IsSeries);
        Assert.False(results[0].IsShortOrNonFeature);

        Assert.Equal("222222", results[1].FilmAffinityId);
        Assert.Equal("Un corto", results[1].CleanTitle);
        Assert.True(results[1].IsShortOrNonFeature);

        Assert.Equal("333333", results[2].FilmAffinityId);
        Assert.True(results[2].IsSeries);
        Assert.Equal("Breaking Bad", results[2].CleanTitle);
    }

    [Fact]
    public void ParseSearchResults_SingleMatchRedirect_ReturnsFilmFromDetailPage()
    {
        var results = _parser.ParseSearchResults(FilmAffinityFixtures.SpanishFilmPage);

        Assert.Single(results);
        Assert.Equal("123456", results[0].FilmAffinityId);
        Assert.Equal("El padrino", results[0].CleanTitle);
        Assert.Equal(1972, results[0].Year);
    }

    [Fact]
    public void ParseSearchResults_MovieCardLayout_IsSupported()
    {
        var results = _parser.ParseSearchResults(FilmAffinityFixtures.MovieCardSearchResultsPage);

        Assert.Equal(2, results.Count);
        Assert.Equal("444444", results[0].FilmAffinityId);
        Assert.Equal("Dune", results[0].CleanTitle);
        Assert.Equal(2021, results[0].Year);
        Assert.Equal("555555", results[1].FilmAffinityId);
        Assert.Equal("Dune: Parte dos", results[1].CleanTitle);
    }

    [Fact]
    public void ParseSearchResults_EmptyHtml_ReturnsEmptyList()
    {
        Assert.Empty(_parser.ParseSearchResults(string.Empty));
        Assert.Empty(_parser.ParseSearchResults("<html><body>Sin resultados</body></html>"));
    }

    [Theory]
    [InlineData("cf-browser-verification")]
    [InlineData("cf_chl_opt")]
    [InlineData("Just a moment...")]
    [InlineData("Attention Required! | Cloudflare")]
    [InlineData("challenges.cloudflare.com")]
    [InlineData("cf-turnstile")]
    [InlineData("challenges.cloudflare.com/turnstile")]
    public void BlockDetector_DetectsCloudflareMarkers(string marker)
    {
        var html = $"<html><body>{marker}</body></html>";

        Assert.True(FilmAffinityBlockDetector.IsChallengeHtml(html));
        Assert.True(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.OK, html));
    }

    [Fact]
    public void BlockDetector_DetectsBlockingStatusCodes()
    {
        Assert.True(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.Forbidden, null));
        Assert.True(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.TooManyRequests, null));
        Assert.True(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.ServiceUnavailable, null));
        Assert.False(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.OK, FilmAffinityFixtures.SpanishFilmPage));
    }

    [Fact]
    public void BlockDetector_RealFilmPage_IsNotAChallenge()
    {
        Assert.True(FilmAffinityBlockDetector.IsChallengeHtml(FilmAffinityFixtures.CloudflareChallengePage));
        Assert.False(FilmAffinityBlockDetector.IsChallengeHtml(FilmAffinityFixtures.SpanishFilmPage));
    }

    [Fact]
    public void ParseSearchResults_EmptyResultsPageWithSidebarLinks_ReturnsEmpty()
    {
        var html = """
            <html>
            <head><meta property="og:title" content="Búsqueda" /></head>
            <body>
                <div class="no-results">No se han encontrado resultados</div>
                <div class="sidebar">
                    <a href="/es/film999999.html">Top 1</a>
                </div>
            </body>
            </html>
            """;

        Assert.Empty(_parser.ParseSearchResults(html));
    }

    [Fact]
    public void ParseSearchResults_YearInYeWSelector_IsParsed()
    {
        var html = """
            <html>
            <body>
                <div class="se-it">
                    <div class="mc-info-container">
                        <div class="mc-title"><a href="/es/film121212.html">El padrino</a></div>
                        <div class="ye-w">1972</div>
                    </div>
                </div>
            </body>
            </html>
            """;

        var results = _parser.ParseSearchResults(html);

        var result = Assert.Single(results);
        Assert.Equal("121212", result.FilmAffinityId);
        Assert.Equal(1972, result.Year);
    }

    [Fact]
    public void ParseFilmPage_OgTitleWithSeriesMarker_DetectsSeries()
    {
        var html = """
            <html>
            <head>
                <meta property="og:title" content="Breaking Bad (Serie de TV)" />
                <link rel="canonical" href="https://www.filmaffinity.com/es/film454545.html" />
            </head>
            <body></body>
            </html>
            """;

        var details = _parser.ParseFilmPage(html);

        Assert.NotNull(details);
        Assert.True(details!.IsSeries);
        Assert.Equal("Breaking Bad (Serie de TV)", details.Title);
    }

    [Fact]
    public void ParseFilmPage_OriginalTitle_KeepsClasslessSpans()
    {
        var html = """
            <html>
            <head><link rel="canonical" href="https://www.filmaffinity.com/es/film565656.html" /></head>
            <body>
                <h1 id="main-title">El padrino</h1>
                <dl class="movie-info">
                    <dt>Título original</dt>
                    <dd><span>The Godfather</span> <span class="aka">(aka)</span></dd>
                </dl>
            </body>
            </html>
            """;

        var details = _parser.ParseFilmPage(html);

        Assert.NotNull(details);
        Assert.Equal("The Godfather", details!.OriginalTitle);
    }

    [Fact]
    public void BlockDetector_NormalFilmPageMentioningTurnstileWord_IsNotBlocked()
    {
        var html = "<html><body><h1 id='main-title'>The Turnstile</h1><p>A story about a turnstile.</p></body></html>";

        Assert.False(FilmAffinityBlockDetector.IsChallengeHtml(html));
        Assert.False(FilmAffinityBlockDetector.IsBlocked(System.Net.HttpStatusCode.OK, html));
    }

    [Theory]
    [InlineData("El padrino (Serie de TV)", "El padrino")]
    [InlineData("Dune (2021)", "Dune")]
    [InlineData("Un corto (C)", "Un corto")]
    [InlineData("The Godfather", "The Godfather")]
    public void CleanTitle_RemovesTypeSuffixesAndYears(string input, string expected)
    {
        Assert.Equal(expected, FilmAffinityHtmlParser.CleanTitle(input));
    }
}
