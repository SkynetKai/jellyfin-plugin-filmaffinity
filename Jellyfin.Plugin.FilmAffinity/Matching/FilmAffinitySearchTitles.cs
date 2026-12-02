namespace Jellyfin.Plugin.FilmAffinity.Matching;

/// <summary>
/// Construye el orden de títulos a usar al buscar en FilmAffinity:
/// primero el título original y, si no hay coincidencia, el título localizado.
/// </summary>
internal static class FilmAffinitySearchTitles
{
    /// <summary>
    /// Devuelve los títulos a buscar, sin duplicados y sin valores vacíos.
    /// </summary>
    /// <param name="originalTitle">Título original.</param>
    /// <param name="name">Título localizado.</param>
    /// <returns>Lista ordenada de títulos a consultar.</returns>
    public static IReadOnlyList<string> Build(string? originalTitle, string? name)
    {
        var titles = new List<string>(2);
        Add(titles, originalTitle);
        Add(titles, name);
        return titles;
    }

    private static void Add(List<string> titles, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var trimmed = value.Trim();
        if (!titles.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            titles.Add(trimmed);
        }
    }
}
