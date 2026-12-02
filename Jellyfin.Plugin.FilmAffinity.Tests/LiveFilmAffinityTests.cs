using System.Net;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

/// <summary>
/// Tests en vivo que hacen peticiones reales a FilmAffinity (excluidos por defecto con
/// <c>--filter "Category!=Live"</c>; se ejecutan con <c>--filter "Category=Live"</c>).
/// Solo son fiables desde Linux, porque en Windows Cloudflare bloquea la huella TLS de .NET (403) aunque <c>curl</c> funcione.
/// </summary>
[Trait("Category", "Live")]
public sealed class LiveFilmAffinityTests : IClassFixture<LiveFilmAffinityFixture>
{
    private readonly LiveFilmAffinityFixture _fixture;

    public LiveFilmAffinityTests(LiveFilmAffinityFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Live_FilmPage_ElPadrino_ParsesPositiveRatingAndNotSeries()
    {
        var details = await _fixture.Client.GetFilmDetailsAsync("809297", CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal("809297", details!.FilmAffinityId);
        Assert.True(details.Rating is > 0f, "La ficha debe devolver una puntuación positiva.");
        Assert.True(details.VoteCount is > 0, "La ficha debe devolver un número de votos positivo.");
        Assert.False(details.IsSeries);
    }

    [Fact]
    public async Task Live_SearchPage_ElPadrino_ReturnsCardsWithExpectedFilm()
    {
        var results = await _fixture.Client.SearchAsync("El padrino", CancellationToken.None);

        Assert.NotEmpty(results);
        var card = Assert.Single(results, r => r.FilmAffinityId == "809297");
        Assert.False(card.IsSeries);
        Assert.True(card.Rating is > 0f, "La tarjeta de búsqueda debe incluir una puntuación positiva.");
    }

    [Fact]
    public async Task Live_SeriesPage_LosSoprano_ParsesPositiveRatingAndIsSeries()
    {
        var details = await _fixture.Client.GetFilmDetailsAsync("402150", CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal("402150", details!.FilmAffinityId);
        Assert.True(details.Rating is > 0f, "La ficha de serie debe devolver una puntuación positiva.");
        Assert.True(details.VoteCount is > 0, "La ficha de serie debe devolver un número de votos positivo.");
        Assert.True(details.IsSeries);
    }
}

/// <summary>
/// Fixture compartida que inicializa un único FilmAffinityClient con rate limiting real.
/// </summary>
public sealed class LiveFilmAffinityFixture : IDisposable
{
    private readonly string _cacheDirectory;
    private readonly LiveHttpClientFactory _httpClientFactory;
    private readonly FilmAffinityRateLimiter _rateLimiter;

    public LiveFilmAffinityFixture()
    {
        _cacheDirectory = Path.Combine(Path.GetTempPath(), "ff-live-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_cacheDirectory);

        var config = new PluginConfiguration
        {
            Locale = "es",
            RequestDelayMs = 4000,
            CacheTtlDays = 0,
            FlareSolverrMode = FlareSolverrMode.Disabled
        };

        _httpClientFactory = new LiveHttpClientFactory();
        _rateLimiter = new FilmAffinityRateLimiter(
            TimeProvider.System,
            configurationProvider: () => config);
        var cache = new FilmAffinityCache(
            Path.Combine(_cacheDirectory, "cache.json"),
            TimeProvider.System,
            NullLogger<FilmAffinityCache>.Instance);

        Client = new FilmAffinityClient(
            _httpClientFactory,
            cache,
            _rateLimiter,
            new FilmAffinityHtmlParser(),
            NullLogger<FilmAffinityClient>.Instance,
            () => config);
    }

    public FilmAffinityClient Client { get; }

    public void Dispose()
    {
        _rateLimiter.Dispose();
        _httpClientFactory.Dispose();
        try
        {
            if (Directory.Exists(_cacheDirectory))
            {
                Directory.Delete(_cacheDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Directorio temporal de tests.
        }
    }

    private sealed class LiveHttpClientFactory : IHttpClientFactory, IDisposable
    {
        private readonly HttpClient _httpClient;

        public LiveHttpClientFactory()
        {
            var handler = new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true
            };
            _httpClient = new HttpClient(handler, disposeHandler: true);
        }

        public HttpClient CreateClient(string name) => _httpClient;

        public void Dispose() => _httpClient.Dispose();
    }
}
