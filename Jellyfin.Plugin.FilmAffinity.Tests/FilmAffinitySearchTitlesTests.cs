using Jellyfin.Plugin.FilmAffinity.Matching;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class FilmAffinitySearchTitlesTests
{
    [Fact]
    public void Build_LatinOriginalAndName_OriginalFirst()
    {
        var titles = FilmAffinitySearchTitles.Build("The Shawshank Redemption", "Cadena perpetua");

        Assert.Equal(new[] { "The Shawshank Redemption", "Cadena perpetua" }, titles);
    }

    [Theory]
    [InlineData("올드보이", "Old Boy")]
    [InlineData("千と千尋の神隠し", "El viaje de Chihiro")]
    [InlineData("Сталкер", "Stalker")]
    public void Build_NonLatinOriginal_SkipsOriginal(string original, string name)
    {
        var titles = FilmAffinitySearchTitles.Build(original, name);

        Assert.Equal(new[] { name }, titles);
    }

    [Fact]
    public void Build_AllNonLatin_KeepsTitlesAsFallback()
    {
        var titles = FilmAffinitySearchTitles.Build("올드보이", "オールド・ボーイ");

        Assert.Equal(new[] { "올드보이", "オールド・ボーイ" }, titles);
    }

    [Fact]
    public void Build_DuplicatesAndBlanks_AreRemoved()
    {
        var titles = FilmAffinitySearchTitles.Build(" Blade Runner ", "blade runner");

        Assert.Equal(new[] { "Blade Runner" }, titles);
        Assert.Equal(new[] { "Old Boy" }, FilmAffinitySearchTitles.Build(null, "Old Boy"));
    }

    [Theory]
    [InlineData("Amélie", true)]
    [InlineData("Łódź 1985", true)]
    [InlineData("Đèn đỏ", true)]
    [InlineData("2001: A Space Odyssey", true)]
    [InlineData("Old Boy 올드보이", false)]
    public void IsLatinScript_DetectsScript(string value, bool expected)
    {
        Assert.Equal(expected, FilmAffinitySearchTitles.IsLatinScript(value));
    }
}
