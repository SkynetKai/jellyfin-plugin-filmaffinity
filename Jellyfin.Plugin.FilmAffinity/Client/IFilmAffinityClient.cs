using Jellyfin.Plugin.FilmAffinity.Models;

namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Cliente de FilmAffinity: búsquedas y fichas, con caché, limitador y FlareSolverr.
/// </summary>
public interface IFilmAffinityClient
{
    /// <summary>
    /// Obtiene la ficha de una película o serie por su identificador de FilmAffinity.
    /// </summary>
    /// <param name="filmAffinityId">Identificador de FilmAffinity.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Ficha encontrada o null si no se pudo obtener/parsear.</returns>
    Task<FilmAffinityFilmDetails?> GetFilmDetailsAsync(string filmAffinityId, CancellationToken cancellationToken);

    /// <summary>
    /// Busca películas y series por título en FilmAffinity.
    /// </summary>
    /// <param name="query">Título a buscar.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Lista de resultados (posiblemente vacía).</returns>
    Task<IReadOnlyList<FilmAffinitySearchResult>> SearchAsync(string query, CancellationToken cancellationToken);
}
