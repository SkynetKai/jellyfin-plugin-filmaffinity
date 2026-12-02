using System.Globalization;
using System.Net;
using System.Text;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Jellyfin.Plugin.FilmAffinity.Providers;
using Jellyfin.Plugin.FilmAffinity.Tests.Fakes;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Xunit.Abstractions;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

/// <summary>
/// Pruebas de extremo a extremo con HTML real de FilmAffinity: proveedor real + cliente real
/// (con caché temporal y matcher reales) sirviendo los fixtures de <c>Fixtures/real/</c> desde
/// un <see cref="HttpMessageHandler"/> falso. Es la prueba de aceptación que se repetirá contra
/// el servidor, así que también comprueba que solo se hace UNA petición HTTP por elemento.
/// </summary>
public sealed class RealHtmlEndToEndTests : IDisposable
{
    private const float DefaultMinimumScore = 0.72f;

    private readonly ITestOutputHelper _output;
    private readonly string _directory;

    /// <summary>
    /// Inicializa el test con una carpeta temporal para la caché.
    /// </summary>
    /// <param name="output">Salida del test (para documentar las puntuaciones del matcher).</param>
    public RealHtmlEndToEndTests(ITestOutputHelper output)
    {
        _output = output;
        _directory = Path.Combine(Path.GetTempPath(), "ff-e2e-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    // --- A) Los episodios sueltos no son largometrajes ---

    [Fact]
    public void ParseSearchResults_RealSearch_BlackMirror_EpisodesAreNotFeaturesAndSeriesIsDetected()
    {
        var results = new FilmAffinityHtmlParser().ParseSearchResults(LoadRealFixture("search_black_mirror.html"));

        Assert.Equal(4, results.Count);

        foreach (var episodeId in new[] { "837017", "375978", "421254" })
        {
            var episode = Assert.Single(results, r => r.FilmAffinityId == episodeId);
            Assert.True(episode.IsShortOrNonFeature, $"El episodio {episodeId} debería marcarse como no-largometraje");
            Assert.False(episode.IsSeries);
        }

        var series = Assert.Single(results, r => r.FilmAffinityId == "800295");
        Assert.True(series.IsSeries);
        Assert.False(series.IsShortOrNonFeature);
    }

    // --- F) Prueba de aceptación de extremo a extremo ---

    [Fact]
    public async Task MovieProvider_RealHtml_BladeRunner_Matches1982WithSearchCardRatingAndOneRequest()
    {
        var handler = CreateSearchOnlyHandler(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Blade Runner"] = "search_blade_runner.html"
        });
        var provider = CreateMovieProvider(handler, new PluginConfiguration());
        var info = new MovieInfo { Name = "Blade Runner", OriginalTitle = "Blade Runner", Year = 1982 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal("358476", result.Item!.ProviderIds["FilmAffinity"]);
        Assert.Equal(8.1f, result.Item.CommunityRating!.Value, 3);
        Assert.Null(result.Item.Name);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("Blade Runner", GetQueryParameter(handler.Requests[0].RequestUri!, "stext"));

        ReportMatchScores("search_blade_runner.html", info.Name, info.OriginalTitle, info.Year, isSeries: false, "358476");
    }

    [Fact]
    public async Task MovieProvider_RealHtml_CadenaPerpetua_UsesOriginalTitleAndIgnores1979Remake()
    {
        var handler = CreateSearchOnlyHandler(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["The Shawshank Redemption"] = "search_cadena_perpetua.html",
            ["Cadena perpetua"] = "search_cadena_perpetua.html"
        });
        var provider = CreateMovieProvider(handler, new PluginConfiguration());
        var info = new MovieInfo
        {
            Name = "Cadena perpetua",
            OriginalTitle = "The Shawshank Redemption",
            Year = 1994
        };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal("161026", result.Item!.ProviderIds["FilmAffinity"]);
        Assert.Equal(8.6f, result.Item.CommunityRating!.Value, 3);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("The Shawshank Redemption", GetQueryParameter(handler.Requests[0].RequestUri!, "stext"));

        ReportMatchScores("search_cadena_perpetua.html", info.Name, info.OriginalTitle, info.Year, isSeries: false, "161026");
    }

    [Fact]
    public async Task MovieProvider_RealHtml_EternalSunshine_MatchesFeatureAndIgnoresShortFilm()
    {
        var handler = CreateSearchOnlyHandler(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Eternal Sunshine of the Spotless Mind"] = "search_eternal.html"
        });
        var provider = CreateMovieProvider(handler, new PluginConfiguration());
        var info = new MovieInfo
        {
            Name = "Eternal Sunshine of the Spotless Mind",
            OriginalTitle = "Eternal Sunshine of the Spotless Mind",
            Year = 2004
        };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal("982810", result.Item!.ProviderIds["FilmAffinity"]);
        Assert.Equal(7.6f, result.Item.CommunityRating!.Value, 3);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("Eternal Sunshine of the Spotless Mind", GetQueryParameter(handler.Requests[0].RequestUri!, "stext"));

        ReportMatchScores("search_eternal.html", info.Name, info.OriginalTitle, info.Year, isSeries: false, "982810");
    }

    [Fact]
    public async Task MovieProvider_RealHtml_CastawayOnTheMoon_HandlesSingleResultRedirect()
    {
        var handler = CreateSearchOnlyHandler(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Castaway on the Moon"] = "search_castaway.html"
        });
        var provider = CreateMovieProvider(handler, new PluginConfiguration());
        var info = new MovieInfo { Name = "Castaway on the Moon", Year = 2009 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal("531112", result.Item!.ProviderIds["FilmAffinity"]);
        Assert.Equal(7.7f, result.Item.CommunityRating!.Value, 3);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("Castaway on the Moon", GetQueryParameter(handler.Requests[0].RequestUri!, "stext"));

        ReportMatchScores("search_castaway.html", info.Name, info.OriginalTitle, info.Year, isSeries: false, "531112");
    }

    [Fact]
    public async Task SeriesProvider_RealHtml_BlackMirror_MatchesSeriesAndNotEpisodes()
    {
        var handler = CreateSearchOnlyHandler(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Black Mirror"] = "search_black_mirror.html"
        });
        var provider = CreateSeriesProvider(handler, new PluginConfiguration());
        var info = new SeriesInfo { Name = "Black Mirror", Year = 2011 };

        var result = await provider.GetMetadata(info, CancellationToken.None);

        Assert.True(result.HasMetadata);
        Assert.Equal("800295", result.Item!.ProviderIds["FilmAffinity"]);
        Assert.Equal(8.2f, result.Item.CommunityRating!.Value, 3);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("Black Mirror", GetQueryParameter(handler.Requests[0].RequestUri!, "stext"));

        ReportMatchScores("search_black_mirror.html", info.Name, info.OriginalTitle, info.Year, isSeries: true, "800295");
    }

    // --- Infraestructura ---

    private FilmAffinityMovieProvider CreateMovieProvider(RecordingHttpMessageHandler handler, PluginConfiguration configuration)
        => new(
            CreateClient(handler, configuration),
            new FilmAffinityMatcher(),
            new StubHttpClientFactory(),
            NullLogger<FilmAffinityMovieProvider>.Instance,
            () => configuration);

    private FilmAffinitySeriesProvider CreateSeriesProvider(RecordingHttpMessageHandler handler, PluginConfiguration configuration)
        => new(
            CreateClient(handler, configuration),
            new FilmAffinityMatcher(),
            new StubHttpClientFactory(),
            NullLogger<FilmAffinitySeriesProvider>.Instance,
            () => configuration);

    private FilmAffinityClient CreateClient(RecordingHttpMessageHandler handler, PluginConfiguration configuration)
    {
        var factory = new StubHttpClientFactory().Map(FilmAffinityClient.HttpClientName, handler);
        var cache = new FilmAffinityCache(
            Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json"),
            TimeProvider.System,
            NullLogger<FilmAffinityCache>.Instance);
        var limiter = new FilmAffinityRateLimiter(
            TimeProvider.System,
            (_, _) => Task.CompletedTask,
            new Random(5),
            () => configuration);

        configuration.Locale = "es";
        configuration.FlareSolverrMode = FlareSolverrMode.Disabled;

        return new FilmAffinityClient(
            factory,
            cache,
            limiter,
            new FilmAffinityHtmlParser(),
            NullLogger<FilmAffinityClient>.Instance,
            () => configuration);
    }

    /// <summary>
    /// Handler que solo sirve búsquedas: cualquier petición a una ficha devuelve 404, de modo que
    /// un GetFilmDetailsAsync inesperado hace fallar la prueba de aceptación.
    /// </summary>
    private static RecordingHttpMessageHandler CreateSearchOnlyHandler(IReadOnlyDictionary<string, string> fixturesByQuery)
        => new(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/search.php", StringComparison.OrdinalIgnoreCase))
            {
                var query = GetQueryParameter(uri, "stext");
                if (query is not null && fixturesByQuery.TryGetValue(query, out var fixture))
                {
                    return RecordingHttpMessageHandler.Html(LoadRealFixture(fixture));
                }
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

    /// <summary>
    /// Documenta las puntuaciones del matcher (ganador y resto) para poder justificar la elección.
    /// </summary>
    private void ReportMatchScores(
        string fixture,
        string? name,
        string? originalTitle,
        int? year,
        bool isSeries,
        string expectedId)
    {
        var candidates = new FilmAffinityHtmlParser().ParseSearchResults(LoadRealFixture(fixture));
        var scored = candidates
            .Select(candidate => (
                Candidate: candidate,
                Score: FilmAffinityMatcher.ScoreCandidate(name, originalTitle, year, isSeries, candidate),
                TitleSimilarity: BestTitleSimilarity(candidate, name, originalTitle)))
            .ToList();

        foreach (var (candidate, score, titleSimilarity) in scored)
        {
            _output.WriteLine(
                "  {0} '{1}' ({2}) serie={3} noLargometraje={4} similitudTitulo={5} => {6}",
                candidate.FilmAffinityId,
                candidate.CleanTitle ?? candidate.Title,
                candidate.Year,
                candidate.IsSeries,
                candidate.IsShortOrNonFeature,
                titleSimilarity.ToString("0.0000", CultureInfo.InvariantCulture),
                score.HasValue ? score.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "rechazado");
        }

        var accepted = scored
            .Where(entry => entry.Score.HasValue)
            .OrderByDescending(entry => entry.Score!.Value)
            .ToList();

        Assert.NotEmpty(accepted);
        _output.WriteLine(
            "  ganador {0} = {1:0.0000}; siguiente aceptado = {2}",
            accepted[0].Candidate.FilmAffinityId,
            accepted[0].Score!.Value,
            accepted.Count > 1
                ? $"{accepted[1].Candidate.FilmAffinityId} = {accepted[1].Score!.Value.ToString("0.0000", CultureInfo.InvariantCulture)}"
                : "ninguno (el resto lo rechaza el tipo o el año)");

        Assert.Equal(expectedId, accepted[0].Candidate.FilmAffinityId);
        Assert.True(accepted[0].Score!.Value >= DefaultMinimumScore);
    }

    private static double BestTitleSimilarity(FilmAffinitySearchResult candidate, params string?[] queryTitles)
    {
        var candidateTitles = new[] { candidate.CleanTitle, candidate.Title, candidate.OriginalTitle }
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .ToArray();
        var best = 0.0;
        foreach (var query in queryTitles.Where(title => !string.IsNullOrWhiteSpace(title)))
        {
            foreach (var candidateTitle in candidateTitles)
            {
                best = Math.Max(best, FilmAffinityMatcher.ComputeTitleSimilarity(query, candidateTitle));
            }
        }

        return best;
    }

    private static string? GetQueryParameter(Uri uri, string name)
    {
        var query = uri.Query.TrimStart('?');
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            if (string.Equals(Uri.UnescapeDataString(part[..separator]), name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(part[(separator + 1)..]);
            }
        }

        return null;
    }

    private static string LoadRealFixture(string fileName)
    {
        var assembly = typeof(RealHtmlEndToEndTests).Assembly;
        var resourceName = $"Jellyfin.Plugin.FilmAffinity.Tests.Fixtures.real.{fileName}";
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            var available = string.Join(", ", assembly.GetManifestResourceNames());
            throw new InvalidOperationException(
                $"No se encontró el recurso embebido '{resourceName}'. Recursos disponibles: [{available}]");
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Nada que hacer: directorio temporal de tests.
        }
    }
}
