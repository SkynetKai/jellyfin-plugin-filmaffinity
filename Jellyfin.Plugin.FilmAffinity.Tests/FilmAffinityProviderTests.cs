using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Providers;
using Jellyfin.Plugin.FilmAffinity.Tests.Fakes;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class FilmAffinityProviderTests
{
    private readonly StubHttpClientFactory _httpClientFactory = new();

    [Fact]
    public async Task MovieProvider_ExplicitId_SetsOnlyRatingAndProviderId()
    {
        var client = new FakeFilmAffinityClient
        {
            DetailsResolver = _ => Details("123456", 8.4f, 1000)
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };
        info.ProviderIds["FilmAffinity"] = "123456";

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.True(result.QueriedById);
        Assert.NotNull(result.Item);
        Assert.Equal(8.4f, result.Item.CommunityRating!.Value, 3);
        Assert.Equal("123456", result.Item.ProviderIds["FilmAffinity"]);

        // Jamás se escriben otros campos: los aporta TMDb.
        Assert.Null(result.Item.Name);
        Assert.Null(result.Item.Overview);
        Assert.Null(result.Item.ProductionYear);
        Assert.Empty(result.Item.Genres);
    }

    [Fact]
    public async Task MovieProvider_NoRating_DoesNotSetCommunityRatingButKeepsProviderId()
    {
        var client = new FakeFilmAffinityClient
        {
            DetailsResolver = _ => new FilmAffinityFilmDetails
            {
                FilmAffinityId = "123456",
                Rating = null,
                VoteCount = 0,
                Title = "El padrino",
                Year = 1972
            }
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };
        info.ProviderIds["FilmAffinity"] = "123456";

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Null(result.Item!.CommunityRating);
        Assert.Equal("123456", result.Item.ProviderIds["FilmAffinity"]);
    }

    [Fact]
    public async Task MovieProvider_TooFewVotes_DoesNotSetCommunityRating()
    {
        var client = new FakeFilmAffinityClient
        {
            DetailsResolver = _ => Details("123456", 8.4f, 5)
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration { MinimumVotes = 100 });
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };
        info.ProviderIds["FilmAffinity"] = "123456";

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Null(result.Item!.CommunityRating);
    }

    [Fact]
    public async Task MovieProvider_SearchMatch_PopulatesRatingFromSearchCardWithoutFetchingDetails()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "El padrino",
                    CleanTitle = "El padrino",
                    Year = 1972,
                    Rating = 8.4f,
                    VoteCount = 1000
                }
            ],
            DetailsResolver = _ => Details("123456", 1.0f, 1)
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino", OriginalTitle = "The Godfather", Year = 1972 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal(8.4f, result.Item!.CommunityRating!.Value, 3);
        Assert.Equal("123456", result.Item.ProviderIds["FilmAffinity"]);
        Assert.Equal("The Godfather", client.RequestedQueries.Single());

        // Sin ID no se pide la ficha: la nota sale de la tarjeta de búsqueda.
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task MovieProvider_SearchMatchWithoutRating_DoesNotSetCommunityRating()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "El padrino",
                    CleanTitle = "El padrino",
                    Year = 1972,
                    Rating = null,
                    VoteCount = null
                }
            ],
            DetailsResolver = _ => Details("123456", 8.4f, 1000)
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Null(result.Item!.CommunityRating);
        Assert.Equal("123456", result.Item.ProviderIds["FilmAffinity"]);
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task MovieProvider_SearchMatchWithTooFewVotes_DoesNotSetCommunityRating()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "El padrino",
                    CleanTitle = "El padrino",
                    Year = 1972,
                    Rating = 8.4f,
                    VoteCount = 5
                }
            ]
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration { MinimumVotes = 100 });
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Null(result.Item!.CommunityRating);
    }

    [Fact]
    public async Task MovieProvider_NoMatch_ReturnsNoMetadata()
    {
        var client = new FakeFilmAffinityClient { SearchResolver = _ => [] };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "Película inexistente", Year = 2020 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.False(result.HasMetadata);
        Assert.Null(result.Item);
    }

    [Fact]
    public async Task MovieProvider_SeriesCandidate_IsRejected()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "Breaking Bad",
                    CleanTitle = "Breaking Bad",
                    Year = 2008,
                    IsSeries = true
                }
            ]
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "Breaking Bad", Year = 2008 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.False(result.HasMetadata);
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task MovieProvider_ShortFilmCandidate_IsRejected()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "Un corto",
                    CleanTitle = "Un corto",
                    Year = 2015,
                    IsShortOrNonFeature = true
                }
            ]
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "Un corto", Year = 2015 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.False(result.HasMetadata);
    }

    [Fact]
    public async Task SeriesProvider_MatchSeries_PopulatesRatingFromSearchCardWithoutFetchingDetails()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "555555",
                    Title = "Breaking Bad (Serie de TV)",
                    CleanTitle = "Breaking Bad",
                    Year = 2008,
                    IsSeries = true,
                    Rating = 9.0f,
                    VoteCount = 123456
                }
            ],
            DetailsResolver = _ => new FilmAffinityFilmDetails
            {
                FilmAffinityId = "555555",
                Rating = 1.0f,
                VoteCount = 1,
                Title = "Breaking Bad",
                Year = 2008,
                IsSeries = true
            }
        };
        var provider = CreateSeriesProvider(client, new PluginConfiguration());
        var info = new SeriesInfo { Name = "Breaking Bad", Year = 2008 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal(9.0f, result.Item!.CommunityRating!.Value, 3);
        Assert.Equal("555555", result.Item.ProviderIds["FilmAffinity"]);
        Assert.Null(result.Item.Name);
        Assert.Null(result.Item.Overview);
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task MovieProvider_GetSearchResults_ByExplicitId_ReturnsSingleResult()
    {
        var client = new FakeFilmAffinityClient { DetailsResolver = _ => Details("123456", 8.4f, 1000) };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino" };
        info.ProviderIds["FilmAffinity"] = "123456";

        var results = (await provider.GetSearchResults(info, CancellationToken.None)).ToList();

        var result = Assert.Single(results);
        Assert.Equal("El padrino", result.Name);
        Assert.Equal("123456", result.ProviderIds["FilmAffinity"]);
    }

    [Fact]
    public async Task MovieProvider_GetSearchResults_FiltersSeriesAndShorts()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult { FilmAffinityId = "1", Title = "El padrino", CleanTitle = "El padrino", Year = 1972 },
                new FilmAffinitySearchResult { FilmAffinityId = "2", Title = "Un corto (C)", CleanTitle = "Un corto", Year = 2015, IsShortOrNonFeature = true },
                new FilmAffinitySearchResult { FilmAffinityId = "3", Title = "Breaking Bad (Serie de TV)", CleanTitle = "Breaking Bad", Year = 2008, IsSeries = true }
            ]
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino", Year = 1972 };

        var results = (await provider.GetSearchResults(info, CancellationToken.None)).ToList();

        var result = Assert.Single(results);
        Assert.Equal("1", result.ProviderIds["FilmAffinity"]);
    }

    [Fact]
    public async Task MovieProvider_Blocked_ReturnsNoMetadataInsteadOfThrowing()
    {
        var client = new FakeFilmAffinityClient { ExceptionToThrow = new Client.FilmAffinityBlockedException() };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo { Name = "El padrino" };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.False(result.HasMetadata);
    }

    [Fact]
    public void ExternalIds_SupportExpectedItemTypes()
    {
        var movieExternalId = new FilmAffinityMovieExternalId();
        var seriesExternalId = new FilmAffinitySeriesExternalId();

        Assert.True(movieExternalId.Supports(new Movie()));
        Assert.False(movieExternalId.Supports(new Series()));
        Assert.Equal(ExternalIdMediaType.Movie, movieExternalId.Type);

        Assert.True(seriesExternalId.Supports(new Series()));
        Assert.False(seriesExternalId.Supports(new Movie()));
        Assert.Equal(ExternalIdMediaType.Series, seriesExternalId.Type);
    }

    [Fact]
    public void ExternalUrlProvider_UsesConfiguredLocale()
    {
        var provider = new FilmAffinityExternalUrlProvider(() => new PluginConfiguration { Locale = "mx" });
        var movie = new Movie();
        movie.ProviderIds["FilmAffinity"] = "123456";

        var urls = provider.GetExternalUrls(movie).ToList();

        Assert.Equal("https://www.filmaffinity.com/mx/film123456.html", Assert.Single(urls));
    }

    [Fact]
    public void ExternalUrlProvider_WithoutProviderId_ReturnsNothing()
    {
        var provider = new FilmAffinityExternalUrlProvider(() => new PluginConfiguration());

        Assert.Empty(provider.GetExternalUrls(new Movie()));
    }

    [Fact]
    public async Task MovieProvider_GetMetadata_FallsBackFromOriginalTitleToLocalizedName()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = query => query == "El viaje de Chihiro"
                ?
                [
                    new FilmAffinitySearchResult
                    {
                        FilmAffinityId = "777777",
                        Title = "El viaje de Chihiro",
                        CleanTitle = "El viaje de Chihiro",
                        Year = 2001,
                        Rating = 8.6f,
                        VoteCount = 500000
                    }
                ]
                : [],
            DetailsResolver = id => new FilmAffinityFilmDetails
            {
                FilmAffinityId = id,
                Rating = 1.0f,
                VoteCount = 1,
                Title = "El viaje de Chihiro",
                Year = 2001
            }
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo
        {
            Name = "El viaje de Chihiro",
            OriginalTitle = "Sen to Chihiro no kamikakushi",
            Year = 2001
        };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal(8.6f, result.Item!.CommunityRating!.Value, 3);
        Assert.Equal(["Sen to Chihiro no kamikakushi", "El viaje de Chihiro"], client.RequestedQueries);
    }

    [Fact]
    public async Task MovieProvider_GetSearchResults_FallsBackFromOriginalTitleToLocalizedName()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = query => query == "Parásitos"
                ?
                [
                    new FilmAffinitySearchResult
                    {
                        FilmAffinityId = "888888",
                        Title = "Parásitos",
                        CleanTitle = "Parásitos",
                        Year = 2019
                    }
                ]
                : []
        };
        var provider = CreateMovieProvider(client, new PluginConfiguration());
        var info = new MovieInfo
        {
            Name = "Parásitos",
            OriginalTitle = "Gisaengchung",
            Year = 2019
        };

        var results = (await provider.GetSearchResults(info, CancellationToken.None)).ToList();

        var result = Assert.Single(results);
        Assert.Equal("888888", result.ProviderIds["FilmAffinity"]);
        Assert.Equal(["Gisaengchung", "Parásitos"], client.RequestedQueries);
    }

    [Theory]
    [InlineData("film123456.html", "https://www.filmaffinity.com/es/film123456.html")]
    [InlineData("https://www.filmaffinity.com/es/film123456.html", "https://www.filmaffinity.com/es/film123456.html")]
    [InlineData("123456", "https://www.filmaffinity.com/es/film123456.html")]
    public void ExternalUrlProvider_NormalizesProviderIds(string id, string expected)
    {
        var provider = new FilmAffinityExternalUrlProvider(() => new PluginConfiguration());
        var movie = new Movie();
        movie.ProviderIds["FilmAffinity"] = id;

        Assert.Equal(expected, Assert.Single(provider.GetExternalUrls(movie)));
    }

    [Fact]
    public void ExternalUrlProvider_IgnoresInvalidProviderIds()
    {
        var provider = new FilmAffinityExternalUrlProvider(() => new PluginConfiguration());
        var movie = new Movie();
        movie.ProviderIds["FilmAffinity"] = "abc";

        Assert.Empty(provider.GetExternalUrls(movie));
    }

    private FilmAffinityMovieProvider CreateMovieProvider(FakeFilmAffinityClient client, PluginConfiguration configuration)
        => new(
            client,
            new FilmAffinityMatcher(),
            _httpClientFactory,
            NullLogger<FilmAffinityMovieProvider>.Instance,
            () => configuration);

    private FilmAffinitySeriesProvider CreateSeriesProvider(FakeFilmAffinityClient client, PluginConfiguration configuration)
        => new(
            client,
            new FilmAffinityMatcher(),
            _httpClientFactory,
            NullLogger<FilmAffinitySeriesProvider>.Instance,
            () => configuration);

    private static FilmAffinityFilmDetails Details(string id, float rating, int votes)
        => new()
        {
            FilmAffinityId = id,
            Rating = rating,
            VoteCount = votes,
            Title = "El padrino",
            Year = 1972
        };
}
