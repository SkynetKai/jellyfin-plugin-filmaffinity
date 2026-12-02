using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Parsing;

namespace Jellyfin.Plugin.FilmAffinity.Matching;

/// <summary>
/// Motor de coincidencias entre los metadatos de Jellyfin y los resultados de FilmAffinity.
/// </summary>
public sealed class FilmAffinityMatcher
{
    /// <summary>
    /// Bonus aplicado cuando el año coincide exactamente.
    /// </summary>
    public const double ExactYearBonus = 0.05;

    /// <summary>
    /// Penalización aplicada cuando el año difiere en 1.
    /// </summary>
    public const double YearTolerancePenalty = 0.03;

    private static readonly Regex AkaRegex = new(@"\s*\(aka.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TypeSuffixRegex = new(
        @"\s*\((Serie de TV|Miniserie de TV|TV Series|TV Miniseries|Cortometraje|Short|Videoclip|Videojuego|TV|C|S)\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NonWordRegex = new(@"[^\p{L}\p{Nd}\s]+", RegexOptions.Compiled);

    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// Devuelve el mejor candidato que supera la puntuación mínima.
    /// </summary>
    /// <param name="queryTitle">Título (localizado) del elemento de Jellyfin.</param>
    /// <param name="queryOriginalTitle">Título original del elemento de Jellyfin (opcional).</param>
    /// <param name="queryYear">Año del elemento de Jellyfin (opcional).</param>
    /// <param name="isSeries">True si el elemento es una serie.</param>
    /// <param name="candidates">Resultados de búsqueda de FilmAffinity.</param>
    /// <param name="minimumScore">Puntuación mínima (0.1 - 1.0).</param>
    /// <returns>Mejor candidato o null si ninguno supera el umbral.</returns>
    public FilmAffinitySearchResult? FindBest(
        string? queryTitle,
        string? queryOriginalTitle,
        int? queryYear,
        bool isSeries,
        IEnumerable<FilmAffinitySearchResult>? candidates,
        double minimumScore)
    {
        if (candidates is null)
        {
            return null;
        }

        var threshold = Math.Clamp(minimumScore, 0.1, 1.0);
        FilmAffinitySearchResult? best = null;
        var bestScore = double.NegativeInfinity;

        foreach (var candidate in candidates)
        {
            var score = ScoreCandidate(queryTitle, queryOriginalTitle, queryYear, isSeries, candidate);
            if (score is null)
            {
                continue;
            }

            if (score.Value > bestScore)
            {
                bestScore = score.Value;
                best = candidate;
            }
        }

        return best is not null && bestScore >= threshold ? best : null;
    }

    /// <summary>
    /// Calcula la puntuación de un candidato.
    /// </summary>
    /// <param name="queryTitle">Título de consulta.</param>
    /// <param name="queryOriginalTitle">Título original de consulta.</param>
    /// <param name="queryYear">Año de consulta.</param>
    /// <param name="isSeries">True si se busca una serie.</param>
    /// <param name="candidate">Candidato de FilmAffinity.</param>
    /// <returns>Puntuación en [0,1] o null si el candidato debe rechazarse.</returns>
    public static double? ScoreCandidate(
        string? queryTitle,
        string? queryOriginalTitle,
        int? queryYear,
        bool isSeries,
        FilmAffinitySearchResult candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (isSeries && !candidate.IsSeries)
        {
            return null;
        }

        if (!isSeries)
        {
            if (candidate.IsSeries || candidate.IsShortOrNonFeature)
            {
                return null;
            }
        }

        var titleSimilarity = ComputeBestTitleSimilarity(queryTitle, queryOriginalTitle, candidate);
        if (titleSimilarity <= 0)
        {
            return null;
        }

        var score = titleSimilarity;

        if (queryYear.HasValue && candidate.Year.HasValue)
        {
            var yearDifference = Math.Abs(queryYear.Value - candidate.Year.Value);
            if (yearDifference > 1)
            {
                return null;
            }

            score += yearDifference == 0 ? ExactYearBonus : -YearTolerancePenalty;
        }

        return Math.Clamp(score, 0.0, 1.0);
    }

    /// <summary>
    /// Compara dos títulos con normalización de diacríticos, puntuación y sufijos de tipo.
    /// </summary>
    /// <param name="first">Primer título.</param>
    /// <param name="second">Segundo título.</param>
    /// <returns>Similitud híbrida (Levenshtein + solapamiento de tokens) en [0,1].</returns>
    public static double ComputeTitleSimilarity(string? first, string? second)
    {
        var left = NormalizeTitle(first);
        var right = NormalizeTitle(second);
        if (left.Length == 0 || right.Length == 0)
        {
            return 0;
        }

        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return 1.0;
        }

        var levenshtein = LevenshteinSimilarity(left, right);
        var tokenOverlap = TokenOverlap(left, right);
        return Math.Clamp((0.6 * levenshtein) + (0.4 * tokenOverlap), 0.0, 1.0);
    }

    /// <summary>
    /// Normaliza un título para compararlo: minúsculas, sin diacríticos, sin sufijos de tipo y sin puntuación.
    /// </summary>
    /// <param name="title">Título original.</param>
    /// <returns>Título normalizado.</returns>
    public static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var text = AkaRegex.Replace(title, " ");
        text = TypeSuffixRegex.Replace(text, " ");

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var withoutDiacritics = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                withoutDiacritics.Append(c);
            }
        }

        var normalized = withoutDiacritics.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        normalized = normalized.Replace('&', ' ');
        normalized = NonWordRegex.Replace(normalized, " ");
        return WhitespaceRegex.Replace(normalized, " ").Trim();
    }

    private static double ComputeBestTitleSimilarity(
        string? queryTitle,
        string? queryOriginalTitle,
        FilmAffinitySearchResult candidate)
    {
        var candidateTitles = new[] { candidate.CleanTitle, candidate.Title }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToArray();
        var queryTitles = new[] { queryTitle, queryOriginalTitle }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToArray();

        if (candidateTitles.Length == 0 || queryTitles.Length == 0)
        {
            return 0;
        }

        var best = 0.0;
        foreach (var query in queryTitles)
        {
            foreach (var candidateTitle in candidateTitles)
            {
                var similarity = ComputeTitleSimilarity(query, candidateTitle);
                if (similarity > best)
                {
                    best = similarity;
                }
            }
        }

        // El título original del candidato (si el listado lo aporta) también cuenta.
        if (!string.IsNullOrWhiteSpace(candidate.OriginalTitle))
        {
            foreach (var query in queryTitles)
            {
                var similarity = ComputeTitleSimilarity(query, candidate.OriginalTitle);
                if (similarity > best)
                {
                    best = similarity;
                }
            }
        }

        return best;
    }

    private static double LevenshteinSimilarity(string left, string right)
    {
        var distance = LevenshteinDistance(left, right);
        var maxLength = Math.Max(left.Length, right.Length);
        return maxLength == 0 ? 1.0 : 1.0 - ((double)distance / maxLength);
    }

    private static int LevenshteinDistance(string left, string right)
    {
        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];

        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    private static double TokenOverlap(string left, string right)
    {
        var leftTokens = left.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        var rightTokens = right.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        if (leftTokens.Length == 0 || rightTokens.Length == 0)
        {
            return 0;
        }

        var intersection = leftTokens.Intersect(rightTokens, StringComparer.Ordinal).Count();
        var union = leftTokens.Length + rightTokens.Length - intersection;
        return union == 0 ? 0 : (double)intersection / union;
    }
}
