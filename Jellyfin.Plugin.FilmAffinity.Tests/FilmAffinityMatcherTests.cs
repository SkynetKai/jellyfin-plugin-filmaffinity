using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class FilmAffinityMatcherTests
{
    private const double Threshold = 0.72;

    private readonly FilmAffinityMatcher _matcher = new();

    [Fact]
    public void FindBest_ExactTitleAndYear_ReturnsCandidate()
    {
        var candidates = new[]
        {
            Candidate("111111", "El padrino", 1972),
            Candidate("222222", "El padrino: Parte II", 1974)
        };

        var best = _matcher.FindBest("El padrino", null, 1972, false, candidates, Threshold);

        Assert.NotNull(best);
        Assert.Equal("111111", best!.FilmAffinityId);
    }

    [Fact]
    public void FindBest_OriginalTitleAgainstLocalizedTitle_Matches()
    {
        var candidates = new[] { Candidate("111111", "The Godfather", 1972) };

        var best = _matcher.FindBest("El padrino", "The Godfather", 1972, false, candidates, Threshold);

        Assert.NotNull(best);
        Assert.Equal("111111", best!.FilmAffinityId);
    }

    [Fact]
    public void FindBest_IgnoresDiacriticsAndPunctuation()
    {
        var candidates = new[] { Candidate("333333", "Amélie", 2001) };

        var best = _matcher.FindBest("Amelie", null, 2001, false, candidates, Threshold);

        Assert.NotNull(best);
        Assert.Equal("333333", best!.FilmAffinityId);
    }

    [Fact]
    public void FindBest_YearDifferenceOfOne_IsAccepted()
    {
        var candidates = new[] { Candidate("444444", "Dune", 2022) };

        var best = _matcher.FindBest("Dune", null, 2021, false, candidates, Threshold);

        Assert.NotNull(best);
    }

    [Fact]
    public void FindBest_YearDifferenceGreaterThanOne_IsRejected()
    {
        var candidates = new[] { Candidate("555555", "Dune", 1984) };

        var best = _matcher.FindBest("Dune", null, 2021, false, candidates, Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void FindBest_MovieQuery_RejectsSeriesCandidate()
    {
        var candidate = Candidate("666666", "Breaking Bad", 2008);
        candidate.IsSeries = true;

        var best = _matcher.FindBest("Breaking Bad", null, 2008, false, [candidate], Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void FindBest_SeriesQuery_RejectsMovieCandidate()
    {
        var best = _matcher.FindBest("Breaking Bad", null, 2008, true, [Candidate("777777", "Breaking Bad", 2008)], Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void FindBest_SeriesQuery_AcceptsSeriesCandidate()
    {
        var candidate = Candidate("666666", "Breaking Bad", 2008);
        candidate.IsSeries = true;

        var best = _matcher.FindBest("Breaking Bad", null, 2008, true, [candidate], Threshold);

        Assert.NotNull(best);
    }

    [Fact]
    public void FindBest_MovieQuery_RejectsShortFilms()
    {
        var candidate = Candidate("888888", "Un corto", 2015);
        candidate.IsShortOrNonFeature = true;

        var best = _matcher.FindBest("Un corto", null, 2015, false, [candidate], Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void FindBest_LowConfidence_IsRejected()
    {
        var candidates = new[] { Candidate("999999", "Una película completamente distinta", 1999) };

        var best = _matcher.FindBest("El padrino", null, 1972, false, candidates, Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void FindBest_NoCandidates_ReturnsNull()
    {
        Assert.Null(_matcher.FindBest("El padrino", null, 1972, false, [], Threshold));
        Assert.Null(_matcher.FindBest("El padrino", null, 1972, false, null, Threshold));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1973)]
    public void FindBest_GodfatherSequel_IsRejected(int? queryYear)
    {
        var candidates = new[] { Candidate("121212", "The Godfather Part II", 1973) };

        var best = _matcher.FindBest("The Godfather", null, queryYear, false, candidates, Threshold);

        Assert.Null(best);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2000)]
    public void FindBest_MatrixSequel_IsRejected(int? queryYear)
    {
        var candidates = new[] { Candidate("131313", "The Matrix Reloaded", 2000) };

        var best = _matcher.FindBest("The Matrix", null, queryYear, false, candidates, Threshold);

        Assert.Null(best);
    }

    [Fact]
    public void ComputeTitleSimilarity_NormalizesSuffixes()
    {
        var similarity = FilmAffinityMatcher.ComputeTitleSimilarity("Chernobyl (Miniserie de TV)", "Chernobyl");

        Assert.True(similarity > 0.95, $"Similitud inesperada: {similarity}");
    }

    private static FilmAffinitySearchResult Candidate(string id, string title, int? year)
        => new()
        {
            FilmAffinityId = id,
            Title = title,
            CleanTitle = title,
            Year = year
        };
}
