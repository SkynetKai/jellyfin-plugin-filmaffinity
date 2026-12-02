namespace Jellyfin.Plugin.FilmAffinity.Matching;

/// <summary>
/// Construye el orden de títulos a usar al buscar en FilmAffinity:
/// primero el título original y, si no hay coincidencia, el título localizado.
/// </summary>
public static class FilmAffinitySearchTitles
{
    /// <summary>
    /// Devuelve los títulos a buscar, sin duplicados y sin valores vacíos.
    /// Los títulos con letras fuera del alfabeto latino (coreano, japonés, cirílico…) se omiten,
    /// porque el buscador de FilmAffinity no los indexa y solo gastarían una petición.
    /// Si ningún título está en alfabeto latino, se devuelven todos para no quedarse sin búsqueda.
    /// </summary>
    /// <param name="originalTitle">Título original.</param>
    /// <param name="name">Título localizado.</param>
    /// <returns>Lista ordenada de títulos a consultar.</returns>
    public static IReadOnlyList<string> Build(string? originalTitle, string? name)
    {
        var titles = new List<string>(2);
        Add(titles, originalTitle);
        Add(titles, name);

        var latin = titles.Where(IsLatinScript).ToList();
        return latin.Count > 0 ? latin : titles;
    }

    /// <summary>
    /// Indica si todas las letras del texto pertenecen al alfabeto latino (incluidas tildes y variantes extendidas).
    /// </summary>
    /// <param name="value">Texto a comprobar.</param>
    /// <returns><c>true</c> si no contiene letras de otros alfabetos.</returns>
    public static bool IsLatinScript(string value)
    {
        foreach (var c in value)
        {
            if (!char.IsLetter(c))
            {
                continue;
            }

            // Latín básico, Latin-1, Latín extendido A/B y Latín extendido adicional.
            var isLatin = c <= 'ɏ' || (c >= 'Ḁ' && c <= 'ỿ');
            if (!isLatin)
            {
                return false;
            }
        }

        return true;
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
