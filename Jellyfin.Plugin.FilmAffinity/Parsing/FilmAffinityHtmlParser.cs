using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Jellyfin.Plugin.FilmAffinity.Models;

namespace Jellyfin.Plugin.FilmAffinity.Parsing;

/// <summary>
/// Parser de HTML de FilmAffinity (fichas y resultados de búsqueda).
/// Trabaja contra la estructura real servida por FilmAffinity (capturas de 2026-12-02):
/// tarjetas <c>div.movie-card</c> dentro de <c>li.se-it</c> y fichas con <c>#main-title</c>,
/// <c>#movie-rat-avg</c>, <c>#movie-count-rat</c> y <c>dl.movie-info</c>.
/// </summary>
public sealed class FilmAffinityHtmlParser
{
    private const string ImageBaseUrl = "https://www.filmaffinity.com";

    private static readonly string[] SeriesMarkers =
    [
        "(Serie de TV)",
        "(Miniserie de TV)",
        "(TV Series)",
        "(TV Miniseries)"
    ];

    private static readonly string[] NonFeatureMarkers =
    [
        "(Cortometraje)",
        "(Short)",
        "(Videoclip)",
        "(Videojuego)",
        "(C)",
        "(S)"
    ];

    /// <summary>
    /// Tipos que FilmAffinity muestra en <c>span.type</c> dentro de las tarjetas de búsqueda.
    /// </summary>
    private static readonly string[] SeriesTypes = ["Serie", "Miniserie", "TV Series", "TV Miniseries"];

    // "Episodio"/"Episode": FilmAffinity devuelve episodios sueltos en las búsquedas por título
    // (span.type = "Episodio" en /es/, "Episode" en /en/). No son largometrajes ni series:
    // se marcan como no-largometraje para que el matcher de películas los descarte.
    private static readonly string[] NonFeatureTypes =
        ["Cortometraje", "Corto", "Videoclip", "Videojuego", "Episodio", "Episode"];

    private static readonly Regex FilmIdRegex = new(@"/film(\d+)\.html", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex YearRegex = new(@"\b(18|19|20)\d{2}\b", RegexOptions.Compiled);

    private static readonly Regex NonDigitsRegex = new(@"\D", RegexOptions.Compiled);

    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    private static readonly Regex TypeSuffixRegex = new(
        @"\s*\((Serie de TV|Miniserie de TV|TV Series|TV Miniseries|Cortometraje|Short|Videoclip|Videojuego|TV|C|S)\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex YearSuffixRegex = new(
        @"\s*\(\s*(18|19|20)\d{2}\s*\)",
        RegexOptions.Compiled);

    private static readonly Regex AkaSuffixRegex = new(@"\s*\(aka.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Extrae el slug del título original de la URL del póster
    /// (<c>the_godfather-488102675-mmed.jpg</c> =&gt; <c>the_godfather</c>).
    /// </summary>
    private static readonly Regex PosterSlugRegex = new(
        @"pics\.filmaffinity\.com/(?<slug>[^/]+?)-\d+-(?:[a-z0-9]+)\.(?:jpe?g|png|webp|gif)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Extrae la ficha de una página de película o serie.
    /// </summary>
    /// <param name="html">HTML de la página.</param>
    /// <param name="fallbackId">Identificador a usar si la página no lo expone.</param>
    /// <returns>Ficha parseada o null si el HTML no parece una ficha.</returns>
    public FilmAffinityFilmDetails? ParseFilmPage(string html, string? fallbackId = null)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var document = LoadDocument(html);
        if (document is null)
        {
            return null;
        }

        var jsonLd = CollectJsonLd(document);
        var rawOgTitle = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:title']"),
            "content");

        var title = ExtractTitle(document, rawOgTitle) ?? ExtractJsonLdName(jsonLd);
        var id = ExtractFilmId(document, fallbackId);

        if (string.IsNullOrWhiteSpace(title) && id is null)
        {
            return null;
        }

        return new FilmAffinityFilmDetails
        {
            FilmAffinityId = id,
            Title = title,
            Rating = ExtractRating(document, jsonLd),
            VoteCount = ExtractVoteCount(document, jsonLd),
            OriginalTitle = ExtractOriginalTitle(document),
            Year = ExtractYear(document, jsonLd, title),
            IsSeries = DetectFilmIsSeries(document, jsonLd, title, rawOgTitle),
            ThumbnailUrl = ExtractFilmThumbnail(document)
        };
    }

    /// <summary>
    /// Extrae los resultados de una página de búsqueda.
    /// </summary>
    /// <param name="html">HTML de la página de búsqueda o de una ficha (redirección a coincidencia única).</param>
    /// <returns>Lista de resultados (posiblemente vacía).</returns>
    public IReadOnlyList<FilmAffinitySearchResult> ParseSearchResults(string html)
    {
        var results = new List<FilmAffinitySearchResult>();
        if (string.IsNullOrWhiteSpace(html))
        {
            return results;
        }

        var document = LoadDocument(html);
        if (document is null)
        {
            return results;
        }

        // FilmAffinity redirige directamente a la ficha cuando la búsqueda tiene una única coincidencia.
        // Se comprueba antes que las tarjetas porque las fichas incluyen plantillas
        // (div.jw-movie-card-templates) con el mismo marcado que las tarjetas de resultados.
        if (IsFilmDetailPage(document))
        {
            var single = BuildSingleResult(document, html);
            if (single is not null)
            {
                results.Add(single);
            }

            return results;
        }

        foreach (var card in SelectSearchCards(document))
        {
            var parsed = ParseSearchCard(card);
            if (parsed is not null)
            {
                results.Add(parsed);
            }
        }

        return results;
    }

    /// <summary>
    /// Limpia un título de FilmAffinity quitando año y sufijos de tipo entre paréntesis.
    /// </summary>
    /// <param name="title">Título original.</param>
    /// <returns>Título limpio o null si queda vacío.</returns>
    public static string? CleanTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var text = TypeSuffixRegex.Replace(title, " ");
        text = YearSuffixRegex.Replace(text, " ");
        text = WhitespaceRegex.Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// Indica si un texto contiene marcadores de serie de televisión.
    /// </summary>
    /// <param name="text">Texto a comprobar.</param>
    /// <returns>True si parece una serie.</returns>
    public static bool ContainsSeriesMarker(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return SeriesMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Indica si un texto contiene marcadores de cortometraje o formato no cinematográfico.
    /// </summary>
    /// <param name="text">Texto a comprobar.</param>
    /// <returns>True si parece un corto/vídeo/videojuego.</returns>
    public static bool ContainsNonFeatureMarker(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return NonFeatureMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static HtmlDocument? LoadDocument(string html)
    {
        try
        {
            var document = new HtmlDocument
            {
                OptionFixNestedTags = true
            };
            document.LoadHtml(html);
            return document;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? ExtractFilmId(HtmlDocument document, string? fallbackId)
    {
        var canonical = Attr(
            document.DocumentNode.SelectSingleNode("//link[translate(@rel,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='canonical']"),
            "href");
        var ogUrl = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:url']"),
            "content");
        var dataMovieId = Attr(
            document.DocumentNode.SelectSingleNode("//*[@data-movie-id]"),
            "data-movie-id");

        return MatchFilmId(canonical)
            ?? MatchFilmId(ogUrl)
            ?? DigitsOnly(dataMovieId)
            ?? DigitsOnly(fallbackId);
    }

    private static string? MatchFilmId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var match = FilmIdRegex.Match(value);
        if (match.Success)
        {
            return match.Groups[1].Value;
        }

        return null;
    }

    private static string? DigitsOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = NonDigitsRegex.Replace(value.Trim(), string.Empty);
        return digits.Length == 0 ? null : digits;
    }

    private static string? ExtractTitle(HtmlDocument document, string? rawOgTitle)
    {
        var mainTitle = document.DocumentNode.SelectSingleNode("//*[@id='main-title']");
        if (mainTitle is not null)
        {
            // En la ficha real el nombre está en span[itemprop=name] y el badge de tipo
            // (span.movie-type > span.type) va aparte, así que se ignora.
            var nameNode = mainTitle.SelectSingleNode(".//*[@itemprop='name']");
            var named = CleanTitle(CleanText(nameNode?.InnerText));
            if (!string.IsNullOrWhiteSpace(named))
            {
                return named;
            }

            var clone = mainTitle.CloneNode(true);
            foreach (var node in clone.SelectNodes(".//*")?.ToList() ?? [])
            {
                var cssClass = node.GetAttributeValue("class", string.Empty);
                if (HasClassToken(cssClass, "movie-type")
                    || HasClassToken(cssClass, "type")
                    || HasClassToken(cssClass, "orig")
                    || HasClassToken(cssClass, "aka"))
                {
                    node.Remove();
                }
            }

            var text = CleanTitle(CleanText(clone.InnerText));
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            text = CleanTitle(CleanText(mainTitle.InnerText));
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        // og:title real: "Los Soprano (Serie de TV) (1999)". El marcador de tipo se usa
        // para detectar la serie, pero el título expuesto debe quedar limpio.
        var ogTitle = CleanTitle(CleanText(rawOgTitle));
        if (!string.IsNullOrWhiteSpace(ogTitle))
        {
            return ogTitle;
        }

        return null;
    }

    private static float? ExtractRating(HtmlDocument document, IReadOnlyList<JsonElement> jsonLd)
    {
        var candidates = new List<string?>
        {
            GetContentOrText(document.DocumentNode.SelectSingleNode("//*[@id='movie-rat-avg']")),
            GetContentOrText(document.DocumentNode.SelectSingleNode("//*[@itemprop='ratingValue']"))
        };

        candidates.AddRange(ExtractJsonLdAggregateValues(jsonLd, "ratingValue"));

        foreach (var candidate in candidates)
        {
            if (TryParseRating(candidate, out var rating))
            {
                return rating;
            }
        }

        return null;
    }

    private static int? ExtractVoteCount(HtmlDocument document, IReadOnlyList<JsonElement> jsonLd)
    {
        var candidates = new List<string?>
        {
            GetContentOrText(document.DocumentNode.SelectSingleNode("//*[@id='movie-count-rat']")),
            GetContentOrText(document.DocumentNode.SelectSingleNode("//*[@itemprop='ratingCount']"))
        };

        candidates.AddRange(ExtractJsonLdAggregateValues(jsonLd, "ratingCount"));

        foreach (var candidate in candidates)
        {
            var digits = DigitsOnly(candidate);
            if (digits is not null && int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var votes))
            {
                return votes;
            }
        }

        return null;
    }

    private static string? ExtractOriginalTitle(HtmlDocument document)
    {
        var definitions = document.DocumentNode.SelectNodes("//dl[contains(@class,'movie-info')]//dt");
        if (definitions is null)
        {
            return null;
        }

        foreach (var dt in definitions)
        {
            var label = NormalizeLabel(dt.InnerText);
            if (label is not ("titulo original" or "original title" or "originaltitel"))
            {
                continue;
            }

            var dd = dt.SelectSingleNode("following-sibling::dd[1]");
            if (dd is null)
            {
                continue;
            }

            var clone = dd.CloneNode(true);
            foreach (var span in clone.SelectNodes(".//span")?.ToList() ?? [])
            {
                var cssClass = span.GetAttributeValue("class", string.Empty);
                var spanText = CleanText(span.InnerText);
                var looksLikeAka = spanText.StartsWith("aka", StringComparison.OrdinalIgnoreCase)
                    || spanText.StartsWith("(aka", StringComparison.OrdinalIgnoreCase);

                if (cssClass.Contains("aka", StringComparison.OrdinalIgnoreCase) || looksLikeAka)
                {
                    span.Remove();
                }
            }

            var text = AkaSuffixRegex.Replace(CleanText(clone.InnerText), string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            text = AkaSuffixRegex.Replace(CleanText(dd.InnerText), string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return null;
    }

    private static int? ExtractYear(HtmlDocument document, IReadOnlyList<JsonElement> jsonLd, string? title)
    {
        var datePublished = GetContentOrText(document.DocumentNode.SelectSingleNode("//*[@itemprop='datePublished']"));
        var year = MatchYear(datePublished);
        if (year.HasValue)
        {
            return year;
        }

        var yearDefinitions = document.DocumentNode.SelectNodes("//dl[contains(@class,'movie-info')]//dt");
        foreach (var dt in yearDefinitions ?? Enumerable.Empty<HtmlNode>())
        {
            var label = NormalizeLabel(dt.InnerText);
            if (label is "ano" or "year")
            {
                var dd = dt.SelectSingleNode("following-sibling::dd[1]");
                year = MatchYear(dd?.InnerText);
                if (year.HasValue)
                {
                    return year;
                }
            }
        }

        foreach (var element in jsonLd)
        {
            if (element.TryGetProperty("datePublished", out var dateProperty))
            {
                year = MatchYear(dateProperty.ValueKind == JsonValueKind.String ? dateProperty.GetString() : dateProperty.ToString());
                if (year.HasValue)
                {
                    return year;
                }
            }
        }

        return MatchYear(title);
    }

    private static string? ExtractFilmThumbnail(HtmlDocument document)
    {
        var image = document.DocumentNode.SelectSingleNode("//*[@id='movie-main-image-container']//img")
            ?? document.DocumentNode.SelectSingleNode("//*[@class='movie-poster']//img")
            ?? document.DocumentNode.SelectSingleNode("//meta[@property='og:image']");
        if (image is null)
        {
            return null;
        }

        var candidate = FirstUsableImageUrl(Attr(image, "data-src"), Attr(image, "src"), Attr(image, "content"));
        return NormalizeImageUrl(candidate);
    }

    /// <summary>
    /// Detecta si la ficha corresponde a una serie usando los marcadores reales:
    /// badge de tipo de #main-title, enlace de género moviegenre.php?genre=TV_*,
    /// alt/title del póster, og:title y JSON-LD.
    /// </summary>
    private static bool DetectFilmIsSeries(
        HtmlDocument document,
        IReadOnlyList<JsonElement> jsonLd,
        string? title,
        string? rawOgTitle)
    {
        if (ContainsSeriesMarker(title) || ContainsSeriesMarker(rawOgTitle))
        {
            return true;
        }

        if (ContainsSeriesType(ExtractMainTitleType(document.DocumentNode.SelectSingleNode("//*[@id='main-title']"))))
        {
            return true;
        }

        if (ContainsSeriesMarker(ExtractPosterText(document)))
        {
            return true;
        }

        if (document.DocumentNode.SelectSingleNode("//a[contains(@href,'moviegenre.php?genre=TV_')]") is not null)
        {
            return true;
        }

        var ogType = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:type']"),
            "content");
        if (!string.IsNullOrWhiteSpace(ogType)
            && (ogType.Contains("tv_show", StringComparison.OrdinalIgnoreCase)
                || ogType.Contains("tv_series", StringComparison.OrdinalIgnoreCase)
                || ogType.Contains("tv_episode", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return ContainsSeriesJsonLd(jsonLd);
    }

    private static bool DetectFilmIsNonFeature(HtmlDocument document)
    {
        if (ContainsNonFeatureMarker(ExtractMainTitleType(document.DocumentNode.SelectSingleNode("//*[@id='main-title']"))))
        {
            return true;
        }

        if (ContainsNonFeatureMarker(ExtractPosterText(document)))
        {
            return true;
        }

        var ogTitle = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:title']"),
            "content");
        return ContainsNonFeatureMarker(ogTitle);
    }

    private static string? ExtractMainTitleType(HtmlNode? mainTitle)
    {
        if (mainTitle is null)
        {
            return null;
        }

        var typeNode = mainTitle.SelectSingleNode(".//*[" + ClassTokenPredicate("movie-type") + "]")
            ?? mainTitle.SelectSingleNode(".//*[" + ClassTokenPredicate("type") + "]");
        return CleanText(typeNode?.InnerText);
    }

    private static string? ExtractPosterText(HtmlDocument document)
    {
        var container = document.DocumentNode.SelectSingleNode("//*[@id='movie-main-image-container']");
        if (container is null)
        {
            return null;
        }

        var link = container.SelectSingleNode(".//a[@title]");
        var image = container.SelectSingleNode(".//img[@alt]");
        var text = string.Join(
            " ",
            new[] { Attr(link, "title"), Attr(image, "alt") }.Where(value => !string.IsNullOrWhiteSpace(value)));
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool ContainsSeriesJsonLd(IReadOnlyList<JsonElement> jsonLd)
    {
        foreach (var element in jsonLd)
        {
            if (!element.TryGetProperty("@type", out var type))
            {
                continue;
            }

            if (type.ValueKind == JsonValueKind.String
                && string.Equals(type.GetString(), "TVSeries", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (type.ValueKind == JsonValueKind.Array
                && type.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String
                    && string.Equals(t.GetString(), "TVSeries", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsSeriesType(string? typeText)
        => !string.IsNullOrWhiteSpace(typeText)
            && SeriesTypes.Any(type => typeText.Contains(type, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsNonFeatureType(string? typeText)
        => !string.IsNullOrWhiteSpace(typeText)
            && NonFeatureTypes.Any(type => typeText.Contains(type, StringComparison.OrdinalIgnoreCase));

    private static bool HasClassToken(string? classAttribute, string token)
        => !string.IsNullOrWhiteSpace(classAttribute)
            && $" {classAttribute} ".Contains($" {token} ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Predicado XPath para localizar un token de clase exacto (evita que "avg" case con "fa-avg-rat-box").
    /// </summary>
    private static string ClassTokenPredicate(string token)
        => $"contains(concat(' ', normalize-space(@class), ' '), ' {token} ')";

    private static bool IsFilmDetailPage(HtmlDocument document)
    {
        var canonical = Attr(
            document.DocumentNode.SelectSingleNode("//link[translate(@rel,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='canonical']"),
            "href");
        if (MatchFilmId(canonical) is not null)
        {
            return true;
        }

        var ogUrl = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:url']"),
            "content");
        if (MatchFilmId(ogUrl) is not null)
        {
            return true;
        }

        // Marcadores estructurales exclusivos de una ficha real.
        return document.DocumentNode.SelectSingleNode("//*[@id='movie-rat-avg']") is not null
            || document.DocumentNode.SelectSingleNode("//*[@id='movie-count-rat']") is not null
            || document.DocumentNode.SelectSingleNode("//*[@id='movie-main-image-container']") is not null
            || document.DocumentNode.SelectSingleNode("//dl[contains(@class,'movie-info')]") is not null;
    }

    private FilmAffinitySearchResult? BuildSingleResult(HtmlDocument document, string html)
    {
        var details = ParseFilmPage(html);
        if (details is null || string.IsNullOrWhiteSpace(details.FilmAffinityId))
        {
            return null;
        }

        return new FilmAffinitySearchResult
        {
            FilmAffinityId = details.FilmAffinityId,
            Title = details.Title,
            CleanTitle = CleanTitle(details.Title),
            OriginalTitle = details.OriginalTitle,
            Year = details.Year,
            Rating = details.Rating,
            VoteCount = details.VoteCount,
            ThumbnailUrl = details.ThumbnailUrl,
            IsSeries = details.IsSeries,
            IsShortOrNonFeature = DetectFilmIsNonFeature(document)
        };
    }

    private static List<HtmlNode> SelectSearchCards(HtmlDocument document)
    {
        var nodes = document.DocumentNode.SelectNodes("//div[" + ClassTokenPredicate("movie-card") + "][@data-movie-id]");
        if (nodes is null || nodes.Count == 0)
        {
            return [];
        }

        return [.. nodes.Where(node => !IsInsideCardTemplate(node))];
    }

    private static bool IsInsideCardTemplate(HtmlNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            var cssClass = ancestor.GetAttributeValue("class", string.Empty);
            if (HasClassToken(cssClass, "jw-movie-card-templates") || HasClassToken(cssClass, "modal"))
            {
                return true;
            }
        }

        return false;
    }

    private static FilmAffinitySearchResult? ParseSearchCard(HtmlNode card)
    {
        var titleContainer = card.SelectSingleNode(".//*[" + ClassTokenPredicate("mc-title") + "]");
        var titleLink = titleContainer?.SelectSingleNode(".//a[@href]")
            ?? card.SelectSingleNode(".//a[contains(@href,'/film')]");

        var id = DigitsOnly(Attr(card, "data-movie-id"))
            ?? DigitsOnly(Attr(card.SelectSingleNode(".//*[@data-movie-id]"), "data-movie-id"))
            ?? MatchFilmId(Attr(titleLink, "href"))
            ?? MatchFilmId(Attr(card.SelectSingleNode(".//a[contains(@href,'/film')]"), "href"));

        if (id is null)
        {
            return null;
        }

        // mc-title contiene dos enlaces (escritorio d-none d-md-inline-block y móvil d-md-none);
        // se toma siempre el primero para no duplicar el título.
        var rawTitle = CleanText(titleLink?.InnerText);
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            rawTitle = CleanText(titleContainer?.InnerText);
        }

        var yearNode = card.SelectSingleNode(".//*[" + ClassTokenPredicate("mc-year") + "]");
        var year = MatchYear(yearNode?.InnerText) ?? MatchYear(rawTitle);

        var thumbnail = ExtractCardThumbnail(card);
        var typeText = ExtractCardTypes(card);
        var posterText = Attr(card.SelectSingleNode(".//img[@alt]"), "alt");

        return new FilmAffinitySearchResult
        {
            FilmAffinityId = id,
            Title = rawTitle,
            CleanTitle = CleanTitle(rawTitle),
            OriginalTitle = ExtractOriginalTitleFromPosterSlug(thumbnail),
            Year = year,
            Rating = ExtractCardRating(card),
            VoteCount = ExtractCardVoteCount(card),
            ThumbnailUrl = thumbnail,
            IsSeries = ContainsSeriesType(typeText) || ContainsSeriesMarker(posterText),
            IsShortOrNonFeature = ContainsNonFeatureType(typeText) || ContainsNonFeatureMarker(posterText)
        };
    }

    private static string? ExtractCardTypes(HtmlNode card)
    {
        var typeNodes = card.SelectNodes(".//*[" + ClassTokenPredicate("type") + "]");
        if (typeNodes is null)
        {
            return null;
        }

        var parts = typeNodes
            .Select(node => CleanText(node.InnerText))
            .Where(text => !string.IsNullOrWhiteSpace(text));
        var joined = string.Join(" ", parts);
        return string.IsNullOrWhiteSpace(joined) ? null : joined;
    }

    private static float? ExtractCardRating(HtmlNode card)
    {
        var node = card.SelectSingleNode(".//*[" + ClassTokenPredicate("avg") + "]");
        return TryParseRating(CleanText(node?.InnerText), out var rating) ? rating : null;
    }

    private static int? ExtractCardVoteCount(HtmlNode card)
    {
        var node = card.SelectSingleNode(".//*[" + ClassTokenPredicate("count") + "]");
        var digits = DigitsOnly(CleanText(node?.InnerText));
        return digits is not null && int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var votes)
            ? votes
            : null;
    }

    private static string? ExtractCardThumbnail(HtmlNode card)
    {
        var image = card.SelectSingleNode(".//div[" + ClassTokenPredicate("mc-poster") + "]//img")
            ?? card.SelectSingleNode(".//img");
        if (image is null)
        {
            return null;
        }

        // Las tarjetas usan lazyload: src apunta a /images/empty.gif y la URL real
        // está en data-srcset (variantes -msmall/-mmed/-large).
        var fromSrcset = SelectSrcsetUrl(Attr(image, "data-srcset"));
        var candidate = FirstUsableImageUrl(fromSrcset, Attr(image, "data-src"), Attr(image, "src"));
        return NormalizeImageUrl(candidate);
    }

    private static string? SelectSrcsetUrl(string? srcset)
    {
        if (string.IsNullOrWhiteSpace(srcset))
        {
            return null;
        }

        var urls = srcset
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0])
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .ToList();

        if (urls.Count == 0)
        {
            return null;
        }

        return urls.FirstOrDefault(url => url.Contains("-mmed", StringComparison.OrdinalIgnoreCase))
            ?? urls[0];
    }

    private static string? FirstUsableImageUrl(params string?[] candidates)
        => candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate) && !IsPlaceholderImage(candidate));

    private static bool IsPlaceholderImage(string? url)
        => !string.IsNullOrWhiteSpace(url)
            && (url.Contains("empty.gif", StringComparison.OrdinalIgnoreCase)
                || url.Contains("blank.gif", StringComparison.OrdinalIgnoreCase)
                || url.Contains("no-image", StringComparison.OrdinalIgnoreCase));

    private static string? ExtractOriginalTitleFromPosterSlug(string? thumbnailUrl)
    {
        if (string.IsNullOrWhiteSpace(thumbnailUrl))
        {
            return null;
        }

        var match = PosterSlugRegex.Match(thumbnailUrl);
        if (!match.Success)
        {
            return null;
        }

        var slug = match.Groups["slug"].Value.Replace('_', ' ').Trim();
        var cleaned = WhitespaceRegex.Replace(slug, " ").Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string? NormalizeImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var trimmed = url.Trim();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return "https:" + trimmed;
        }

        if (trimmed.StartsWith("/", StringComparison.Ordinal))
        {
            return ImageBaseUrl + trimmed;
        }

        return trimmed;
    }

    private static string? Attr(HtmlNode? node, string name)
    {
        if (node is null)
        {
            return null;
        }

        var value = node.GetAttributeValue(name, string.Empty);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string? GetContentOrText(HtmlNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var content = Attr(node, "content") ?? Attr(node, "datetime");
        return string.IsNullOrWhiteSpace(content) ? CleanText(node.InnerText) : content;
    }

    private static bool TryParseRating(string? raw, out float rating)
    {
        rating = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
        if (text is "--" or "-" || text.Length == 0)
        {
            return false;
        }

        text = text.Replace(',', '.');
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (parsed < 0f || parsed > 10f)
        {
            return false;
        }

        rating = parsed;
        return true;
    }

    private static int? MatchYear(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = YearRegex.Match(text);
        if (!match.Success || !int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
        {
            return null;
        }

        return year;
    }

    private static string NormalizeLabel(string? text)
    {
        var cleaned = (text ?? string.Empty).Trim().ToLowerInvariant();
        var normalized = cleaned.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC).TrimEnd(':');
    }

    private static string CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decoded = HtmlEntity.DeEntitize(text);
        return WhitespaceRegex.Replace(decoded, " ").Trim();
    }

    private static List<JsonElement> CollectJsonLd(HtmlDocument document)
    {
        var elements = new List<JsonElement>();
        var scripts = document.DocumentNode.SelectNodes("//script[@type='application/ld+json']");
        if (scripts is null)
        {
            return elements;
        }

        foreach (var script in scripts)
        {
            var raw = script.InnerText;
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            try
            {
                using var jsonDocument = JsonDocument.Parse(raw, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });
                FlattenJsonLd(jsonDocument.RootElement, elements);
            }
            catch (JsonException)
            {
                // Ignoramos bloques JSON-LD inválidos.
            }
        }

        return elements;
    }

    private static void FlattenJsonLd(JsonElement element, List<JsonElement> output)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    FlattenJsonLd(item, output);
                }

                break;
            case JsonValueKind.Object:
                output.Add(element.Clone());
                if (element.TryGetProperty("@graph", out var graph))
                {
                    FlattenJsonLd(graph, output);
                }

                break;
        }
    }

    private static IEnumerable<string?> ExtractJsonLdAggregateValues(IReadOnlyList<JsonElement> jsonLd, string property)
    {
        foreach (var element in jsonLd)
        {
            if (!element.TryGetProperty("aggregateRating", out var aggregate)
                || aggregate.ValueKind != JsonValueKind.Object
                || !aggregate.TryGetProperty(property, out var value))
            {
                continue;
            }

            yield return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            };
        }
    }

    private static string? ExtractJsonLdName(IReadOnlyList<JsonElement> jsonLd)
    {
        foreach (var element in jsonLd)
        {
            if (element.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
            {
                var value = CleanText(name.GetString());
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }

        return null;
    }
}
