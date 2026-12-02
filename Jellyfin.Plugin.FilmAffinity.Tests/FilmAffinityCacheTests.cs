using System.Text.Json;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public sealed class FilmAffinityCacheTests : IDisposable
{
    // Instante y marca de tiempo de una entrada recién guardada: siempre dentro del TTL.
    private static readonly DateTimeOffset FreshEntryNow = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
    private const string FreshEntryTimestamp = "2026-01-01T00:00:00+00:00";

    private readonly string _directory;
    private readonly string _filePath;

    public FilmAffinityCacheTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "ff-cache-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "cache.json");
    }

    [Fact]
    public void StoreFilm_PersistsAcrossInstances()
    {
        var first = CreateCache();
        first.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        var second = CreateCache();
        var found = second.TryGetFilm("es", "123456", 7, out var details);

        Assert.True(found);
        Assert.NotNull(details);
        Assert.Equal(8.4f, details!.Rating!.Value, 3);
        Assert.True(File.Exists(_filePath));
    }

    [Fact]
    public void TryGetFilm_ExpiresAfterTtl()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var cache = CreateCache(time);
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        time.Advance(TimeSpan.FromDays(8));

        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));
    }

    [Fact]
    public void TryGet_WithZeroTtl_DisablesHitsWithoutDeletingOrRewritingTheFile()
    {
        var cache = CreateCache();
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);
        cache.StoreSearch(
            "es",
            "el padrino",
            [new FilmAffinitySearchResult { FilmAffinityId = "123456", CleanTitle = "El padrino", Year = 1972 }],
            7);
        var fileBefore = File.ReadAllText(_filePath);

        Assert.False(cache.TryGetFilm("es", "123456", 0, out _));
        Assert.False(cache.TryGetSearch("es", "el padrino", 0, out _));

        // Desactivar la caché temporalmente no debe borrar ni reescribir cache.json.
        Assert.Equal(fileBefore, File.ReadAllText(_filePath));

        Assert.True(cache.TryGetFilm("es", "123456", 7, out var details));
        Assert.Equal(8.4f, details!.Rating!.Value, 3);
        Assert.True(cache.TryGetSearch("es", "el padrino", 7, out var results));
        Assert.Single(results!);
    }

    [Fact]
    public void SearchMiss_UsesShorterTtl()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var cache = CreateCache(time);
        cache.StoreSearchMiss("es", "pelicula inexistente", 7);

        Assert.True(cache.TryGetSearch("es", "pelicula inexistente", 7, out var results));
        Assert.NotNull(results);
        Assert.Empty(results!);

        time.Advance(TimeSpan.FromHours(25));

        Assert.False(cache.TryGetSearch("es", "pelicula inexistente", 7, out _));
    }

    [Fact]
    public void PositiveSearch_LastsLongerThanNegativeSearch()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "el padrino",
            [new FilmAffinitySearchResult { FilmAffinityId = "123456", CleanTitle = "El padrino", Year = 1972 }],
            7);

        time.Advance(TimeSpan.FromHours(25));

        Assert.True(cache.TryGetSearch("es", "el padrino", 7, out var results));
        Assert.Single(results!);
    }

    [Fact]
    public void CorruptCacheFile_IsHandledAndReplacedOnNextWrite()
    {
        File.WriteAllText(_filePath, "{ esto no es json valido ");

        var cache = CreateCache();

        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));
        cache.StoreFilm("es", "123456", Details("123456", 7.8f, 50), 7);

        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.True(document.RootElement.TryGetProperty("entries", out _));

        var reloaded = CreateCache();
        Assert.True(reloaded.TryGetFilm("es", "123456", 7, out var details));
        Assert.Equal(7.8f, details!.Rating!.Value, 3);
    }

    [Fact]
    public void StoreFilm_WritesCurrentSchemaVersionInTheCacheFile()
    {
        var cache = CreateCache();
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.True(document.RootElement.TryGetProperty("schemaVersion", out var schemaVersion));
        Assert.Equal(FilmAffinityCacheFile.CurrentSchemaVersion, schemaVersion.GetInt32());
        Assert.True(FilmAffinityCacheFile.CurrentSchemaVersion >= 2);
    }

    [Fact]
    public void LegacyCacheFileWithoutSchemaVersion_IsDiscardedEvenWithFreshEntries()
    {
        // Caché de la v1: sin "schemaVersion" y con resultados de búsqueda mal parseados.
        // La entrada está DENTRO del TTL (fetchedAtUtc = ahora), así que solo el descarte por
        // versión de esquema puede impedir que se sirva: si se acepta el fichero, el test falla.
        var time = new FakeTimeProvider(FreshEntryNow);
        File.WriteAllText(_filePath, CacheJson(schemaProperties: string.Empty, FreshEntryTimestamp));

        var cache = CreateCache(time);

        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));
    }

    [Fact]
    public void CacheFileWithDifferentSchemaVersion_IsDiscardedEvenWithFreshEntries()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        File.WriteAllText(_filePath, CacheJson("\"schemaVersion\":99,", FreshEntryTimestamp));

        var cache = CreateCache(time);

        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));

        // Tras descartar el fichero, la siguiente escritura usa el esquema actual.
        cache.StoreFilm("es", "654321", Details("654321", 7.5f, 100), 7);
        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.Equal(
            FilmAffinityCacheFile.CurrentSchemaVersion,
            document.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public void CacheFileWithCurrentSchemaVersionAndFreshEntries_IsReused()
    {
        // Control: con la versión de esquema actual y una entrada dentro del TTL la caché SÍ se usa.
        var time = new FakeTimeProvider(FreshEntryNow);
        File.WriteAllText(
            _filePath,
            CacheJson($"\"schemaVersion\":{FilmAffinityCacheFile.CurrentSchemaVersion},", FreshEntryTimestamp));

        var cache = CreateCache(time);

        Assert.True(cache.TryGetFilm("es", "123456", 7, out var details));
        Assert.NotNull(details);
        Assert.Equal(8.4f, details!.Rating!.Value, 3);
        Assert.Equal(1000, details.VoteCount);
    }

    [Fact]
    public void StoreFilm_WritesAtomicallyAndLeavesNoTempFile()
    {
        var cache = CreateCache();
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        Assert.True(File.Exists(_filePath));
        Assert.False(File.Exists(_filePath + ".tmp"));

        using var document = JsonDocument.Parse(File.ReadAllText(_filePath));
        Assert.True(document.RootElement.TryGetProperty("entries", out var entries));
        Assert.True(entries.TryGetProperty("film:es:123456", out _));
    }

    [Fact]
    public void Clear_RemovesFileAndEntries()
    {
        var cache = CreateCache();
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        cache.Clear();

        Assert.False(File.Exists(_filePath));
        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));
    }

    [Fact]
    public void MissingCacheFile_IsTreatedAsEmpty()
    {
        var cache = CreateCache();

        Assert.False(cache.TryGetFilm("es", "123456", 7, out _));
        Assert.False(cache.TryGetSearch("es", "el padrino", 7, out _));
    }

    [Fact]
    public void FilmCache_IsIsolatedByLocale()
    {
        var cache = CreateCache();
        cache.StoreFilm("es", "123456", Details("123456", 8.4f, 1000), 7);

        Assert.True(cache.TryGetFilm("es", "123456", 7, out _));
        Assert.False(cache.TryGetFilm("mx", "123456", 7, out _));
    }

    [Fact]
    public void TryGetFilm_ReusesFreshSearchCardWhenDedicatedFilmEntryIsMissing()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "old boy",
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "262430",
                    Title = "Old Boy",
                    CleanTitle = "Old Boy",
                    OriginalTitle = "Oldeuboi",
                    Year = 2003,
                    Rating = 7.8f,
                    VoteCount = 75291,
                    IsSeries = false
                }
            ],
            30);
        var fileBefore = File.ReadAllText(_filePath);

        var found = cache.TryGetFilm("es", "262430", 30, out var details);

        Assert.True(found);
        Assert.NotNull(details);
        Assert.Equal("262430", details!.FilmAffinityId);
        Assert.Equal("Old Boy", details.Title);
        Assert.Equal(2003, details.Year);
        Assert.Equal(7.8f, details.Rating!.Value, 3);
        Assert.Equal(75291, details.VoteCount);
        Assert.False(details.IsSeries);
        Assert.Equal(fileBefore, File.ReadAllText(_filePath));
    }

    [Fact]
    public void TryGetFilm_PrefersDedicatedFilmEntryOverSearchCard()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "el padrino",
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    CleanTitle = "El padrino",
                    Year = 1972,
                    Rating = 8.4f,
                    VoteCount = 1000
                }
            ],
            30);
        cache.StoreFilm("es", "123456", Details("123456", 9.0f, 50000), 30);

        var found = cache.TryGetFilm("es", "123456", 30, out var details);

        Assert.True(found);
        Assert.Equal(9.0f, details!.Rating!.Value, 3);
        Assert.Equal(50000, details.VoteCount);
    }

    [Fact]
    public void TryGetFilm_DoesNotReuseExpiredOrZeroTtlSearchCards()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "old boy",
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "262430",
                    CleanTitle = "Old Boy",
                    Year = 2003,
                    Rating = 7.8f,
                    VoteCount = 75291
                }
            ],
            30);

        Assert.False(cache.TryGetFilm("es", "262430", 0, out _));

        time.Advance(TimeSpan.FromDays(31));
        Assert.False(cache.TryGetFilm("es", "262430", 30, out _));
    }

    [Fact]
    public void TryGetFilm_EnforcesLocaleIsolationWhenReusingSearchCards()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "old boy",
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "262430",
                    CleanTitle = "Old Boy",
                    Year = 2003,
                    Rating = 7.8f,
                    VoteCount = 75291
                }
            ],
            30);

        Assert.True(cache.TryGetFilm("es", "262430", 30, out _));
        Assert.False(cache.TryGetFilm("mx", "262430", 30, out _));
    }

    [Fact]
    public void TryGetFilm_IgnoresSearchCardsWithoutRating()
    {
        var time = new FakeTimeProvider(FreshEntryNow);
        var cache = CreateCache(time);
        cache.StoreSearch(
            "es",
            "proximamente",
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "999111",
                    CleanTitle = "Proximamente",
                    Year = 2027,
                    Rating = null,
                    VoteCount = null
                }
            ],
            30);

        Assert.False(cache.TryGetFilm("es", "999111", 30, out _));
    }

    private FilmAffinityCache CreateCache(TimeProvider? timeProvider = null)
        => new(_filePath, timeProvider ?? TimeProvider.System, NullLogger<FilmAffinityCache>.Instance);

    /// <summary>
    /// Fichero de caché de una sola ficha, con la versión de esquema indicada ("" = sin "schemaVersion").
    /// </summary>
    private static string CacheJson(string schemaProperties, string fetchedAtUtc)
        => "{"
           + schemaProperties
           + "\"entries\":{\"film:es:123456\":{\"key\":\"film:es:123456\",\"fetchedAtUtc\":\""
           + fetchedAtUtc
           + "\",\"isMiss\":false,\"film\":{\"filmAffinityId\":\"123456\",\"rating\":8.4,\"voteCount\":1000,\"title\":\"El padrino\",\"year\":1972}}}}";

    private static FilmAffinityFilmDetails Details(string id, float rating, int votes)
        => new()
        {
            FilmAffinityId = id,
            Rating = rating,
            VoteCount = votes,
            Title = "El padrino",
            Year = 1972
        };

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
