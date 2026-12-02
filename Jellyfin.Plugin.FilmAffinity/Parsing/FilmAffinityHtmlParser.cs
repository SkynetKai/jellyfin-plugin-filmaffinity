using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Jellyfin.Plugin.FilmAffinity.Models;

namespace Jellyfin.Plugin.FilmAffinity.Parsing;

/// <summary>
/// Parser de HTML de FilmAffinity (fichas y resultados de búsqueda).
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
        var title = ExtractTitle(document) ?? ExtractJsonLdName(jsonLd);
        var id = ExtractFilmId(document, fallbackId);

        if (string.IsNullOrWhiteSpace(title) && id is null)
        {
            return null;
        }

        var details = new FilmAffinityFilmDetails
        {
            FilmAffinityId = id,
            Title = title,
            Rating = ExtractRating(document, jsonLd),
            VoteCount = ExtractVoteCount(document, jsonLd),
            OriginalTitle = ExtractOriginalTitle(document),
            Year = ExtractYear(document, jsonLd, title),
            IsSeries = DetectIsSeries(jsonLd, title, null),
            ThumbnailUrl = ExtractFilmThumbnail(document)
        };

        return details;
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

        var cards = SelectSearchCards(document);
        if (cards.Count == 0)
        {
            // Solo es una redirección a ficha si el documento tiene marcadores de ficha reales.
            // Una página de "sin resultados" con enlaces del sidebar no debe producir un falso positivo.
            if (!HasFilmPageMarkers(document))
            {
                return results;
            }

            // FilmAffinity redirige directamente a la ficha cuando hay una única coincidencia.
            var single = ParseFilmPage(html);
            if (single is not null && !string.IsNullOrWhiteSpace(single.FilmAffinityId))
            {
                var rawTitle = single.Title;
                results.Add(new FilmAffinitySearchResult
                {
                    FilmAffinityId = single.FilmAffinityId,
                    Title = rawTitle,
                    CleanTitle = CleanTitle(rawTitle),
                    OriginalTitle = single.OriginalTitle,
                    Year = single.Year,
                    ThumbnailUrl = single.ThumbnailUrl,
                    IsSeries = single.IsSeries,
                    IsShortOrNonFeature = DetectNonFeature(null, rawTitle)
                });
            }

            return results;
        }

        foreach (var card in cards)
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

    private static string? ExtractTitle(HtmlDocument document)
    {
        var mainTitle = document.DocumentNode.SelectSingleNode("//*[@id='main-title']");
        if (mainTitle is not null)
        {
            var clone = mainTitle.CloneNode(true);
            foreach (var node in clone.SelectNodes(".//span | .//a")?.ToList() ?? [])
            {
                var cssClass = node.GetAttributeValue("class", string.Empty);
                if (cssClass.Contains("orig", StringComparison.OrdinalIgnoreCase)
                    || cssClass.Contains("aka", StringComparison.OrdinalIgnoreCase))
                {
                    node.Remove();
                }
            }

            var text = CleanText(clone.InnerText);
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            text = CleanText(mainTitle.InnerText);
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        var ogTitle = Attr(
            document.DocumentNode.SelectSingleNode("//meta[translate(@property,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz')='og:title']"),
            "content");
        if (!string.IsNullOrWhiteSpace(ogTitle))
        {
            // No se quita el sufijo de tipo aquí: DetectIsSeries necesita verlo.
            // Para mostrar títulos limpios ya existe CleanTitle.
            var cleaned = CleanText(ogTitle);
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                return cleaned;
            }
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

        var candidate = Attr(image, "data-src")
            ?? Attr(image, "src")
            ?? Attr(image, "content");
        return NormalizeImageUrl(candidate);
    }

    private static bool DetectIsSeries(IReadOnlyList<JsonElement> jsonLd, string? title, string? extraText)
    {
        if (ContainsSeriesMarker(title) || ContainsSeriesMarker(extraText))
        {
            return true;
        }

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

    private static bool DetectNonFeature(string? cardText, string? title)
        => ContainsNonFeatureMarker(cardText) || ContainsNonFeatureMarker(title);

    private static bool HasFilmPageMarkers(HtmlDocument document)
    {
        if (document.DocumentNode.SelectSingleNode("//*[@id='main-title']") is not null
            || document.DocumentNode.SelectSingleNode("//*[@id='movie-rat-avg']") is not null)
        {
            return true;
        }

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
        return MatchFilmId(ogUrl) is not null;
    }

    private static List<HtmlNode> SelectSearchCards(HtmlDocument document)
    {
        var seIt = document.DocumentNode.SelectNodes("//div[contains(@class,'se-it')]");
        if (seIt is not null && seIt.Count > 0)
        {
            return [.. seIt];
        }

        var movieCards = document.DocumentNode.SelectNodes("//div[contains(@class,'movie-card')]");
        if (movieCards is not null && movieCards.Count > 0)
        {
            return [.. movieCards];
        }

        var infoContainers = document.DocumentNode.SelectNodes("//div[contains(@class,'mc-info-container')]");
        if (infoContainers is not null && infoContainers.Count > 0)
        {
            return [.. infoContainers];
        }

        return [];
    }

    private static FilmAffinitySearchResult? ParseSearchCard(HtmlNode card)
    {
        var link = card.SelectSingleNode(".//a[contains(@href,'film')]")
            ?? card.SelectSingleNode(".//a[@href]");
        var href = Attr(link, "href");

        var id = DigitsOnly(Attr(card, "data-movie-id"))
            ?? MatchFilmId(href)
            ?? DigitsOnly(Attr(card.SelectSingleNode(".//*[@data-movie-id]"), "data-movie-id"));

        if (id is null)
        {
            return null;
        }

        var titleNode = card.SelectSingleNode(".//*[contains(@class,'mc-title')]");
        var rawTitle = CleanText(titleNode?.InnerText);
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            rawTitle = CleanText(link?.InnerText);
        }

        var yearNode = card.SelectSingleNode(".//*[contains(@class,'ye-w') or contains(@class,'mc-year')]");
        var year = MatchYear(yearNode?.InnerText) ?? MatchYear(rawTitle);

        var image = card.SelectSingleNode(".//img");
        var thumbnail = image is null
            ? null
            : NormalizeImageUrl(Attr(image, "data-src") ?? Attr(image, "src"));

        var cardText = CleanText(card.InnerText);

        return new FilmAffinitySearchResult
        {
            FilmAffinityId = id,
            Title = rawTitle,
            CleanTitle = CleanTitle(rawTitle),
            Year = year,
            ThumbnailUrl = thumbnail,
            IsSeries = DetectIsSeries([], rawTitle, cardText),
            IsShortOrNonFeature = DetectNonFeature(rawTitle, cardText)
        };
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
