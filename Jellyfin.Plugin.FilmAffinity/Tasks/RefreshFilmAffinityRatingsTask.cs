using Jellyfin.Data.Enums;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Tasks;

/// <summary>
/// Resultado del refresco de un elemento individual.
/// </summary>
public enum FilmAffinityRefreshOutcome
{
    /// <summary>
    /// No se encontró coincidencia o no hay nota válida.
    /// </summary>
    Skipped = 0,

    /// <summary>
    /// Se actualizó el ID y/o la puntuación.
    /// </summary>
    Updated = 1,

    /// <summary>
    /// No había cambios que guardar.
    /// </summary>
    NoChange = 2,

    /// <summary>
    /// FilmAffinity bloqueó las peticiones; hay que abortar el resto.
    /// </summary>
    Blocked = 3,

    /// <summary>
    /// Se alcanzó el presupuesto global de peticiones por hora; se pospone el resto.
    /// </summary>
    BudgetExhausted = 4
}

/// <summary>
/// Tarea programada que refresca las puntuaciones de FilmAffinity de toda la biblioteca.
/// </summary>
public class RefreshFilmAffinityRatingsTask : IScheduledTask
{
    /// <summary>
    /// Clave de la tarea programada.
    /// </summary>
    public const string TaskKey = "FilmAffinityRefreshRatings";

    private const string ProviderKey = "FilmAffinity";

    private readonly ILibraryManager _libraryManager;
    private readonly IFilmAffinityClient _client;
    private readonly FilmAffinityMatcher _matcher;
    private readonly ILogger<RefreshFilmAffinityRatingsTask> _logger;
    private readonly Func<PluginConfiguration> _configurationProvider;

    /// <summary>
    /// Inicializa la tarea.
    /// </summary>
    public RefreshFilmAffinityRatingsTask(
        ILibraryManager libraryManager,
        IFilmAffinityClient client,
        FilmAffinityMatcher matcher,
        ILogger<RefreshFilmAffinityRatingsTask> logger,
        Func<PluginConfiguration>? configurationProvider = null)
    {
        _libraryManager = libraryManager;
        _client = client;
        _matcher = matcher;
        _logger = logger;
        _configurationProvider = configurationProvider ?? (() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
    }

    /// <inheritdoc />
    public string Name => "Actualizar puntuaciones de FilmAffinity";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description =>
        "Recorre películas y series y actualiza su nota de FilmAffinity. Nunca borra una nota existente.";

    /// <inheritdoc />
    public string Category => "Biblioteca";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo
            {
                // En Jellyfin 12.x Type es TaskTriggerInfoType (enum); en 10.10 era string.
                Type = TaskTriggerInfoType.IntervalTrigger,
                IntervalTicks = TimeSpan.FromDays(1).Ticks
            }
        ];
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = CurrentConfiguration();
        if (!config.EnableScheduledTask)
        {
            _logger.LogInformation("La tarea de FilmAffinity está desactivada en la configuración; no se hace nada");
            progress?.Report(100);
            return;
        }

        var items = OrderForRefresh(GetItemsToRefresh(config));
        var total = items.Count;
        _logger.LogInformation("FilmAffinity: refrescando {Count} elementos", total);

        // El cupo de la ejecución se mide en peticiones de red, no en elementos: un elemento
        // servido desde caché no consume cupo y uno que necesita búsqueda y ficha consume dos
        // (o una, porque sin ID ya solo se pide la búsqueda).
        var requestLimit = config.ScheduledTaskMaxRequestsPerRun;
        var initialRequests = _client.NetworkRequestCount;
        var processed = 0;

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (requestLimit > 0 && _client.NetworkRequestCount - initialRequests >= requestLimit)
            {
                _logger.LogInformation(
                    "FilmAffinity: alcanzado el límite de {Limit} peticiones de esta ejecución; quedan {Pending} elementos sin procesar (se retomarán en la próxima)",
                    requestLimit,
                    total - processed);
                break;
            }

            FilmAffinityRefreshOutcome outcome;
            try
            {
                outcome = await RefreshItemAsync(item, config, cancellationToken).ConfigureAwait(false);
            }
            catch (FilmAffinityBlockedException ex) when (ex.IsLocalBudgetLimit)
            {
                _logger.LogInformation("FilmAffinity: alcanzado el límite global de peticiones por hora; se detiene la tarea y el resto quedará para la próxima ejecución");
                progress?.Report(100);
                return;
            }
            catch (FilmAffinityBlockedException ex)
            {
                _logger.LogWarning(ex, "FilmAffinity bloqueó las peticiones; se aborta el resto de la tarea");
                progress?.Report(100);
                return;
            }

            processed++;
            if (outcome == FilmAffinityRefreshOutcome.BudgetExhausted)
            {
                _logger.LogInformation("FilmAffinity: alcanzado el límite global de peticiones por hora; se detiene la tarea y el resto quedará para la próxima ejecución");
                progress?.Report(100);
                return;
            }

            if (outcome == FilmAffinityRefreshOutcome.Blocked)
            {
                _logger.LogWarning("FilmAffinity bloqueó las peticiones; se aborta el resto de la tarea");
                progress?.Report(100);
                return;
            }

            if (outcome == FilmAffinityRefreshOutcome.Updated)
            {
                _logger.LogInformation("FilmAffinity: actualizado '{Name}'", item.Name);
            }

            progress?.Report(total == 0 ? 100 : (double)processed / total * 100);
        }

        progress?.Report(100);
    }

    /// <summary>
    /// Obtiene los elementos a refrescar. Es virtual para poder sustituirlo en tests.
    /// </summary>
    /// <param name="config">Configuración vigente.</param>
    /// <returns>Lista de elementos a procesar.</returns>
    protected virtual IReadOnlyList<BaseItem> GetItemsToRefresh(PluginConfiguration config)
    {
        var query = new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            IsVirtualItem = false,
            Recursive = true
        };

        return _libraryManager.GetItemList(query) ?? [];
    }

    /// <summary>
    /// Ordena los elementos dejando delante los que aún no tienen ID de FilmAffinity: son los
    /// que necesitan red para buscar y así el cupo de peticiones se aprovecha en lo más útil.
    /// </summary>
    private static List<BaseItem> OrderForRefresh(IEnumerable<BaseItem> items)
        => items
            .OrderBy(item => GetProviderId(item) is null ? 0 : 1)
            .ToList();

    /// <summary>
    /// Refresca la puntuación y el ID de FilmAffinity de un único elemento.
    /// No borra nunca una nota existente si FilmAffinity no devuelve una nota válida.
    /// </summary>
    /// <param name="item">Elemento de Jellyfin.</param>
    /// <param name="config">Configuración a aplicar.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Resultado del refresco.</returns>
    public async Task<FilmAffinityRefreshOutcome> RefreshItemAsync(
        BaseItem item,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(config);

        var isSeries = item is Series;
        var existingId = GetProviderId(item);

        FilmAffinityFilmDetails? details = null;
        try
        {
            if (existingId is not null)
            {
                details = await _client.GetFilmDetailsAsync(existingId, cancellationToken).ConfigureAwait(false);

                // Un ID ya curado por el usuario no se sustituye por una búsqueda por título.
                if (details is null)
                {
                    _logger.LogDebug(
                        "FilmAffinity no devolvió la ficha del ID existente {Id} de '{Name}'; se conserva el ID y no se busca por título",
                        existingId,
                        item.Name);
                    return FilmAffinityRefreshOutcome.Skipped;
                }
            }
            else
            {
                var searchTitles = FilmAffinitySearchTitles.Build(item.OriginalTitle, item.Name);
                foreach (var searchTitle in searchTitles)
                {
                    var candidates = await _client.SearchAsync(searchTitle, cancellationToken).ConfigureAwait(false);
                    var best = _matcher.FindBest(
                        item.Name,
                        item.OriginalTitle,
                        item.ProductionYear,
                        isSeries,
                        candidates,
                        config.MinimumMatchScore);

                    if (best is null)
                    {
                        continue;
                    }

                    // La nota sale de la tarjeta de búsqueda: no se pide la ficha, que sería
                    // una petición HTTP extra por cada elemento sin ID.
                    details = best.ToDetails();
                    break;
                }
            }
        }
        catch (FilmAffinityBlockedException ex)
        {
            return ex.IsLocalBudgetLimit
                ? FilmAffinityRefreshOutcome.BudgetExhausted
                : FilmAffinityRefreshOutcome.Blocked;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Error de red consultando FilmAffinity para '{Name}'; se omite este elemento", item.Name);
            return FilmAffinityRefreshOutcome.Skipped;
        }

        if (details is null || string.IsNullOrWhiteSpace(details.FilmAffinityId) || details.IsSeries != isSeries)
        {
            return FilmAffinityRefreshOutcome.Skipped;
        }

        var hasValidRating = details.Rating.HasValue && (details.VoteCount ?? 0) >= config.MinimumVotes;
        if (!hasValidRating)
        {
            // No tocamos nada: ni ID ni nota. Una nota de TMDb/IMDb existente se conserva.
            return FilmAffinityRefreshOutcome.Skipped;
        }

        var rating = details.Rating!.Value;
        var idChanged = !string.Equals(existingId, details.FilmAffinityId, StringComparison.Ordinal);
        var ratingChanged = !item.CommunityRating.HasValue
            || Math.Abs(item.CommunityRating.Value - rating) > 0.001f;

        if (!idChanged && !ratingChanged)
        {
            return FilmAffinityRefreshOutcome.NoChange;
        }

        if (idChanged)
        {
            item.ProviderIds[ProviderKey] = details.FilmAffinityId;
        }

        if (ratingChanged)
        {
            item.CommunityRating = rating;
        }

        await UpdateItemAsync(item, cancellationToken).ConfigureAwait(false);
        return FilmAffinityRefreshOutcome.Updated;
    }

    /// <summary>
    /// Persiste los cambios del elemento. Es virtual para poder sustituirlo en tests.
    /// </summary>
    /// <param name="item">Elemento modificado.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    protected virtual async Task UpdateItemAsync(BaseItem item, CancellationToken cancellationToken)
    {
        await _libraryManager
            .UpdateItemAsync(item, item.GetParent(), ItemUpdateType.MetadataEdit, cancellationToken)
            .ConfigureAwait(false);
    }

    private static string? GetProviderId(BaseItem item)
    {
        foreach (var pair in item.ProviderIds)
        {
            if (string.Equals(pair.Key, ProviderKey, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(pair.Value))
            {
                return pair.Value.Trim();
            }
        }

        return null;
    }

    private PluginConfiguration CurrentConfiguration()
        => _configurationProvider() ?? new PluginConfiguration();
}
