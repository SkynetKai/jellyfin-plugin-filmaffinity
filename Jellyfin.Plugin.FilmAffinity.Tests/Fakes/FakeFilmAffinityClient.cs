using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Models;

namespace Jellyfin.Plugin.FilmAffinity.Tests.Fakes;

/// <summary>
/// Cliente de FilmAffinity falso para tests de proveedores y tarea programada.
/// </summary>
public sealed class FakeFilmAffinityClient : IFilmAffinityClient
{
    /// <summary>
    /// Función que resuelve fichas por ID.
    /// </summary>
    public Func<string, FilmAffinityFilmDetails?> DetailsResolver { get; set; } = _ => null;

    /// <summary>
    /// Función que resuelve búsquedas.
    /// </summary>
    public Func<string, IReadOnlyList<FilmAffinitySearchResult>> SearchResolver { get; set; } = _ => [];

    /// <summary>
    /// Excepción a lanzar en cualquier llamada (por ejemplo FilmAffinityBlockedException).
    /// </summary>
    public Exception? ExceptionToThrow { get; set; }

    /// <summary>
    /// Permite lanzar una excepción distinta según la consulta de búsqueda.
    /// </summary>
    public Func<string, Exception?>? SearchExceptionResolver { get; set; }

    /// <summary>
    /// Permite lanzar una excepción distinta según el ID solicitado.
    /// </summary>
    public Func<string, Exception?>? DetailsExceptionResolver { get; set; }

    /// <summary>
    /// IDs solicitados.
    /// </summary>
    public List<string> RequestedIds { get; } = [];

    /// <summary>
    /// Consultas de búsqueda solicitadas.
    /// </summary>
    public List<string> RequestedQueries { get; } = [];

    /// <inheritdoc />
    public Task<FilmAffinityFilmDetails?> GetFilmDetailsAsync(string filmAffinityId, CancellationToken cancellationToken)
    {
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<FilmAffinityFilmDetails?>(ExceptionToThrow);
        }

        var detailException = DetailsExceptionResolver?.Invoke(filmAffinityId);
        if (detailException is not null)
        {
            return Task.FromException<FilmAffinityFilmDetails?>(detailException);
        }

        RequestedIds.Add(filmAffinityId);
        return Task.FromResult(DetailsResolver(filmAffinityId));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FilmAffinitySearchResult>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<IReadOnlyList<FilmAffinitySearchResult>>(ExceptionToThrow);
        }

        var searchException = SearchExceptionResolver?.Invoke(query);
        if (searchException is not null)
        {
            RequestedQueries.Add(query);
            return Task.FromException<IReadOnlyList<FilmAffinitySearchResult>>(searchException);
        }

        RequestedQueries.Add(query);
        return Task.FromResult(SearchResolver(query));
    }
}
