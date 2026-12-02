using System.Reflection;
using System.Text;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

/// <summary>
/// Tests contra extractos reales capturados de FilmAffinity (2026-12-02)
/// para documentar y reproducir los fallos del parser actual con HTML real.
/// </summary>
public class RealHtmlParserTests
{
    private readonly FilmAffinityHtmlParser _parser = new();

    private static string LoadRealFixture(string fileName)
    {
        var assembly = typeof(RealHtmlParserTests).Assembly;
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

    // --- Fichas (ParseFilmPage) ---

    [Fact]
    public void ParseFilmPage_RealMovie_ElPadrino_ExtractsIdTitleOriginalTitleYearRatingVotesAndPoster()
    {
        var details = _parser.ParseFilmPage(LoadRealFixture("film_padrino.html"));

        Assert.NotNull(details);
        Assert.Equal("809297", details!.FilmAffinityId);
        Assert.Equal("El padrino", details.Title);
        Assert.Equal("The Godfather", details.OriginalTitle);
        Assert.Equal(1972, details.Year);
        Assert.NotNull(details.Rating);
        Assert.Equal(9.0f, details.Rating!.Value, 3);
        Assert.Equal(179178, details.VoteCount);
        Assert.False(details.IsSeries);
        Assert.Equal("https://pics.filmaffinity.com/the_godfather-488102675-mmed.jpg", details.ThumbnailUrl);
    }

    [Fact]
    public void ParseFilmPage_RealSeries_LosSoprano_DetectsIsSeries()
    {
        var details = _parser.ParseFilmPage(LoadRealFixture("film_soprano.html"));

        Assert.NotNull(details);
        Assert.Equal("402150", details!.FilmAffinityId);
        Assert.Equal("The Sopranos", details.OriginalTitle);
        Assert.Equal(1999, details.Year);
        Assert.NotNull(details.Rating);
        Assert.Equal(8.5f, details.Rating!.Value, 3);
        Assert.Equal(62116, details.VoteCount);
        Assert.True(details.IsSeries);
    }

    [Fact]
    public void ParseFilmPage_RealSeries_LosSoprano_TitleExcludesSerieBadge()
    {
        var details = _parser.ParseFilmPage(LoadRealFixture("film_soprano.html"));

        Assert.NotNull(details);
        Assert.Equal("Los Soprano", details!.Title);
    }

    [Fact]
    public void ParseFilmPage_RealSeries_BlackMirror_DetectsSeriesAndCleanTitle()
    {
        var details = _parser.ParseFilmPage(LoadRealFixture("film_black_mirror.html"));

        Assert.NotNull(details);
        Assert.Equal("800295", details!.FilmAffinityId);
        Assert.Equal("Black Mirror", details.Title);
        Assert.Equal("Black Mirror", details.OriginalTitle);
        Assert.Equal(2011, details.Year);
        Assert.NotNull(details.Rating);
        Assert.Equal(8.2f, details.Rating!.Value, 3);
        Assert.Equal(39350, details.VoteCount);
        Assert.Equal("https://pics.filmaffinity.com/black_mirror-872421892-mmed.jpg", details.ThumbnailUrl);
        Assert.True(details.IsSeries);
    }

    [Fact]
    public void ParseFilmPage_RealMovieWithoutRating_ReturnsNullRating()
    {
        var details = _parser.ParseFilmPage(LoadRealFixture("film_sin_nota.html"));

        Assert.NotNull(details);
        Assert.Equal("315301", details!.FilmAffinityId);
        Assert.Equal("El padrino de Green Bay", details.Title);
        Assert.Equal("The godfather of Green Bay", details.OriginalTitle);
        Assert.Equal(2005, details.Year);
        Assert.Null(details.Rating);
        Assert.Null(details.VoteCount);
        Assert.False(details.IsSeries);
        Assert.Equal("https://pics.filmaffinity.com/the_godfather_of_green_bay-551660896-mmed.jpg", details.ThumbnailUrl);
    }

    // --- Búsquedas con tarjetas (ParseSearchResults) ---

    [Fact]
    public void ParseSearchResults_RealSearch_ElPadrino_TitleIsNotDuplicated()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_padrino.html"));

        Assert.Equal(5, results.Count);
        var card = Assert.Single(results, r => r.FilmAffinityId == "809297");
        Assert.Equal("El padrino", card.Title);
        Assert.Equal("El padrino", card.CleanTitle);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_ElPadrino_ThumbnailUrlComesFromDataSrcset()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_padrino.html"));

        var card = Assert.Single(results, r => r.FilmAffinityId == "809297");
        Assert.NotNull(card.ThumbnailUrl);
        Assert.DoesNotContain("empty.gif", card.ThumbnailUrl, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("https://pics.filmaffinity.com/the_godfather-488102675-", card.ThumbnailUrl, StringComparison.Ordinal);
        Assert.EndsWith(".jpg", card.ThumbnailUrl, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_ElPadrino_ExtractsCardRatingVotesAndYear()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_padrino.html"));

        var first = Assert.Single(results, r => r.FilmAffinityId == "809297");
        Assert.Equal(1972, first.Year);
        Assert.NotNull(first.Rating);
        Assert.Equal(9.0f, first.Rating!.Value, 3);
        Assert.Equal(179178, first.VoteCount);

        var second = Assert.Single(results, r => r.FilmAffinityId == "730528");
        Assert.Equal(1974, second.Year);
        Assert.NotNull(second.Rating);
        Assert.Equal(8.9f, second.Rating!.Value, 3);
        Assert.Equal(143397, second.VoteCount);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_ElPadrino_DetectsSeriesCard()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_padrino.html"));

        var seriesCard = Assert.Single(results, r => r.FilmAffinityId == "304815");
        Assert.Equal(2019, seriesCard.Year);
        Assert.True(seriesCard.IsSeries);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_LosSoprano_DetectsSeriesCardAndDistinguishesFilm()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_soprano.html"));

        Assert.Equal(3, results.Count);

        var series = Assert.Single(results, r => r.FilmAffinityId == "402150");
        Assert.True(series.IsSeries);
        Assert.Equal(1999, series.Year);
        Assert.Equal("Los Soprano", series.CleanTitle);
        Assert.Equal("the sopranos", series.OriginalTitle, ignoreCase: true);
        Assert.NotNull(series.Rating);
        Assert.Equal(8.5f, series.Rating!.Value, 3);
        Assert.Equal(62116, series.VoteCount);

        var film = Assert.Single(results, r => r.FilmAffinityId == "853321");
        Assert.False(film.IsSeries);
        Assert.Equal(2021, film.Year);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_EternalSunshine_DerivesOriginalTitleFromPosterSlug()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_eternal.html"));

        Assert.Equal(2, results.Count);
        var card = Assert.Single(results, r => r.FilmAffinityId == "982810");
        Assert.Equal("eternal sunshine of the spotless mind", card.OriginalTitle, ignoreCase: true);
        Assert.Equal("¡Olvídate de mí!", card.CleanTitle);
        Assert.Equal(2004, card.Year);
        Assert.NotNull(card.Rating);
        Assert.Equal(7.6f, card.Rating!.Value, 3);
        Assert.Equal(109123, card.VoteCount);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_EternalSunshine_DetectsShortFilmCard()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_eternal.html"));

        var shortCard = Assert.Single(results, r => r.FilmAffinityId == "629226");
        Assert.Equal(2015, shortCard.Year);
        Assert.True(shortCard.IsShortOrNonFeature);
        Assert.False(shortCard.IsSeries);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_DersuUzala_ParsesBothVersions()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_dersu.html"));

        Assert.Equal(2, results.Count);

        var kurosawa = Assert.Single(results, r => r.FilmAffinityId == "478505");
        Assert.Equal(1975, kurosawa.Year);
        Assert.Equal("Dersu Uzala (El cazador)", kurosawa.CleanTitle);
        Assert.Equal("dersu uzala", kurosawa.OriginalTitle, ignoreCase: true);
        Assert.NotNull(kurosawa.Rating);
        Assert.Equal(8.3f, kurosawa.Rating!.Value, 3);
        Assert.Equal(35561, kurosawa.VoteCount);
        Assert.False(kurosawa.IsSeries);

        var babayan = Assert.Single(results, r => r.FilmAffinityId == "120564");
        Assert.Equal(1961, babayan.Year);
        Assert.Equal("Dersu Uzala", babayan.CleanTitle);
        Assert.NotNull(babayan.Rating);
        Assert.Equal(7.5f, babayan.Rating!.Value, 3);
        Assert.Equal(242, babayan.VoteCount);
        Assert.False(babayan.IsSeries);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_BlackMirror_DetectsSeriesCard()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_black_mirror.html"));

        Assert.Equal(4, results.Count);
        var series = Assert.Single(results, r => r.FilmAffinityId == "800295");
        Assert.True(series.IsSeries);
        Assert.Equal("Black Mirror", series.CleanTitle);
        Assert.Equal(2011, series.Year);
        Assert.NotNull(series.Rating);
        Assert.Equal(8.2f, series.Rating!.Value, 3);
        Assert.Equal(39350, series.VoteCount);
        Assert.NotNull(series.ThumbnailUrl);
        Assert.DoesNotContain("empty.gif", series.ThumbnailUrl, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("https://pics.filmaffinity.com/black_mirror-872421892-", series.ThumbnailUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_BladeRunner_ParsesCards()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_blade_runner.html"));

        Assert.Equal(5, results.Count);

        var original = Assert.Single(results, r => r.FilmAffinityId == "358476");
        Assert.Equal("Blade Runner", original.CleanTitle);
        Assert.Equal(1982, original.Year);
        Assert.False(original.IsSeries);
        Assert.NotNull(original.Rating);
        Assert.Equal(8.1f, original.Rating!.Value, 3);
        Assert.Equal(140958, original.VoteCount);
        Assert.NotNull(original.ThumbnailUrl);
        Assert.DoesNotContain("empty.gif", original.ThumbnailUrl, StringComparison.OrdinalIgnoreCase);

        var sequel = Assert.Single(results, r => r.FilmAffinityId == "236626");
        Assert.Equal("Blade Runner 2049", sequel.CleanTitle);
        Assert.Equal(2017, sequel.Year);
        Assert.False(sequel.IsSeries);
        Assert.NotNull(sequel.Rating);
        Assert.Equal(7.0f, sequel.Rating!.Value, 3);
        Assert.Equal(49862, sequel.VoteCount);

        var miniSeries = Assert.Single(results, r => r.FilmAffinityId == "775031");
        Assert.Equal(2026, miniSeries.Year);
        Assert.True(miniSeries.IsSeries);

        var shortAnime = Assert.Single(results, r => r.FilmAffinityId == "529253");
        Assert.True(shortAnime.IsShortOrNonFeature);
    }

    [Fact]
    public void ParseSearchResults_RealSearch_CadenaPerpetua_ParsesMatchWithOriginalTitleSlug()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_cadena_perpetua.html"));

        Assert.Equal(4, results.Count);

        var film = Assert.Single(results, r => r.FilmAffinityId == "161026");
        Assert.Equal("the shawshank redemption", film.OriginalTitle, ignoreCase: true);
        Assert.Equal("Cadena perpetua", film.CleanTitle);
        Assert.Equal("Cadena perpetua", film.Title);
        Assert.Equal(1994, film.Year);
        Assert.False(film.IsSeries);
        Assert.NotNull(film.Rating);
        Assert.Equal(8.6f, film.Rating!.Value, 3);
        Assert.Equal(174267, film.VoteCount);
        Assert.NotNull(film.ThumbnailUrl);
        Assert.DoesNotContain("empty.gif", film.ThumbnailUrl, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("https://pics.filmaffinity.com/the_shawshank_redemption-576140557-", film.ThumbnailUrl, StringComparison.Ordinal);

        var series = Assert.Single(results, r => r.FilmAffinityId == "222014");
        Assert.True(series.IsSeries);
        Assert.Equal(2020, series.Year);
    }

    // --- Redirecciones a ficha única y página vacía (advsearch2) ---

    [Fact]
    public void ParseSearchResults_RealRedirect_AmaneceQueNoEsPoco_ReturnsSingleResult()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_amanece.html"));

        var result = Assert.Single(results);
        Assert.Equal("567541", result.FilmAffinityId);
        Assert.Equal("Amanece, que no es poco", result.CleanTitle);
        Assert.Equal("Amanece, que no es poco", result.OriginalTitle);
        Assert.Equal(1989, result.Year);
        Assert.False(result.IsSeries);
    }

    [Fact]
    public void ParseSearchResults_RealRedirect_CastawayOnTheMoon_ReturnsSingleResult()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_castaway.html"));

        var result = Assert.Single(results);
        Assert.Equal("531112", result.FilmAffinityId);
        Assert.Equal("Castaway on the Moon", result.CleanTitle);
        Assert.Equal("Kimssi pyoryugi (Kim's Island)", result.OriginalTitle);
        Assert.Equal(2009, result.Year);
        Assert.False(result.IsSeries);
    }

    [Fact]
    public void ParseSearchResults_RealEmptyRedirect_AdvSearch2_ReturnsEmptyList()
    {
        var results = _parser.ParseSearchResults(LoadRealFixture("search_empty.html"));

        Assert.Empty(results);
    }
}
