using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Providers;

/// <summary>
/// Base común de los proveedores de metadatos de FilmAffinity.
/// Solo escribe CommunityRating y ProviderIds["FilmAffinity"].
/// </summary>
/// <typeparam name="TItem">Tipo de elemento de Jellyfin (Movie o Series).</typeparam>
/// <typeparam name="TLookupInfo">Tipo de información de búsqueda.</typeparam>
public abstract class FilmAffinityProviderBase<TItem, TLookupInfo> : IRemoteMetadataProvider<TItem, TLookupInfo>, IHasOrder
    where TItem : BaseItem, IHasLookupInfo<TLookupInfo>, new()
    where TLookupInfo : ItemLookupInfo, new()
{
    /// <summary>
    /// Clave del proveedor en ProviderIds.
    /// </summary>
    public const string ProviderKey = "FilmAffinity";

    private readonly IFilmAffinityClient _client;
    private readonly FilmAffinityMatcher _matcher;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;
    private readonly Func<PluginConfiguration> _configurationProvider;

    /// <summary>
    /// Inicializa la base del proveedor.
    /// </summary>
    protected FilmAffinityProviderBase(
        IFilmAffinityClient client,
        FilmAffinityMatcher matcher,
        IHttpClientFactory httpClientFactory,
        ILogger logger,
        Func<PluginConfiguration>? configurationProvider = null)
    {
        _client = client;
        _matcher = matcher;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _configurationProvider = configurationProvider ?? (() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
    }

    /// <inheritdoc />
    public string Name => ProviderKey;

    /// <inheritdoc />
    public int Order => 0;

    /// <summary>
    /// True si el proveedor trabaja con series.
    /// </summary>
    protected abstract bool IsSeriesItem { get; }

    /// <summary>
    /// Descripción legible del tipo de elemento, para logs.
    /// </summary>
    protected abstract string ItemKindLabel { get; }

    /// <inheritdoc />
    public async Task<MetadataResult<TItem>> GetMetadata(TLookupInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new MetadataResult<TItem> { Provider = Name };
        var config = CurrentConfiguration();

        try
        {
            var details = await ResolveDetailsAsync(info, config, result, cancellationToken).ConfigureAwait(false);
            if (details is null || string.IsNullOrWhiteSpace(details.FilmAffinityId))
            {
                return result;
            }

            if (details.IsSeries != IsSeriesItem)
            {
                _logger.LogDebug(
                    "FilmAffinity devolvió un tipo incompatible ({IsSeries}) para {Label} '{Title}'; se descarta",
                    details.IsSeries,
                    ItemKindLabel,
                    details.Title);
                return result;
            }

            var item = new TItem();
            item.ProviderIds[ProviderKey] = details.FilmAffinityId;

            // Solo escribimos la nota; Name/Overview/ProductionYear/Genres/People/Images se dejan a otros proveedores.
            if (details.Rating.HasValue && (details.VoteCount ?? 0) >= config.MinimumVotes)
            {
                item.CommunityRating = details.Rating;
            }

            result.Item = item;
            result.HasMetadata = true;
            return result;
        }
        catch (FilmAffinityBlockedException ex) when (ex.IsLocalBudgetLimit)
        {
            _logger.LogInformation("{Message} Se omite {Label} '{Title}'", ex.Message, ItemKindLabel, info.Name);
            return result;
        }
        catch (FilmAffinityBlockedException ex)
        {
            _logger.LogWarning(ex, "FilmAffinity está bloqueado; se omite {Label} '{Title}'", ItemKindLabel, info.Name);
            return result;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Error de red consultando FilmAffinity para {Label} '{Title}'", ItemKindLabel, info.Name);
            return result;
        }
    }

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(TLookupInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        var results = new List<RemoteSearchResult>();
        var config = CurrentConfiguration();

        try
        {
            var explicitId = GetProviderId(info.ProviderIds);
            if (explicitId is not null)
            {
                var details = await _client.GetFilmDetailsAsync(explicitId, cancellationToken).ConfigureAwait(false);
                if (details is not null && details.IsSeries == IsSeriesItem)
                {
                    results.Add(ToSearchResult(details));
                }

                return results;
            }

            var searchTitles = FilmAffinitySearchTitles.Build(info.OriginalTitle, info.Name);
            foreach (var searchTitle in searchTitles)
            {
                var candidates = await _client.SearchAsync(searchTitle, cancellationToken).ConfigureAwait(false);
                foreach (var candidate in candidates)
                {
                    if (candidate.IsSeries != IsSeriesItem)
                    {
                        continue;
                    }

                    if (!IsSeriesItem && candidate.IsShortOrNonFeature)
                    {
                        continue;
                    }

                    results.Add(new RemoteSearchResult
                    {
                        Name = candidate.CleanTitle ?? candidate.Title,
                        ProductionYear = candidate.Year,
                        ImageUrl = candidate.ThumbnailUrl,
                        SearchProviderName = Name,
                        ProviderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            [ProviderKey] = candidate.FilmAffinityId
                        }
                    });
                }

                // Si el título original no dio resultados, probamos el título localizado.
                if (results.Count > 0)
                {
                    break;
                }
            }
        }
        catch (FilmAffinityBlockedException ex) when (ex.IsLocalBudgetLimit)
        {
            _logger.LogInformation("{Message} Sin búsqueda para '{Title}'", ex.Message, info.Name);
        }
        catch (FilmAffinityBlockedException ex)
        {
            _logger.LogWarning(ex, "FilmAffinity está bloqueado; no hay resultados de búsqueda para '{Title}'", info.Name);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Error de red buscando en FilmAffinity '{Title}'", info.Name);
        }

        return results;
    }

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(FilmAffinityClient.HttpClientName);
        return client.GetAsync(new Uri(url, UriKind.Absolute), cancellationToken);
    }

    /// <summary>
    /// Resuelve la ficha de FilmAffinity a partir del ID existente o de una búsqueda por título.
    /// Con ID se pide la ficha; sin ID se usa la tarjeta de búsqueda tal cual (nota y votos
    /// incluidos) para no gastar una petición HTTP extra ni depender de la ficha.
    /// </summary>
    private async Task<FilmAffinityFilmDetails?> ResolveDetailsAsync(
        TLookupInfo info,
        PluginConfiguration config,
        MetadataResult<TItem> result,
        CancellationToken cancellationToken)
    {
        var explicitId = GetProviderId(info.ProviderIds);
        if (explicitId is not null)
        {
            result.QueriedById = true;
            return await _client.GetFilmDetailsAsync(explicitId, cancellationToken).ConfigureAwait(false);
        }

        var searchTitles = FilmAffinitySearchTitles.Build(info.OriginalTitle, info.Name);
        foreach (var searchTitle in searchTitles)
        {
            var candidates = await _client.SearchAsync(searchTitle, cancellationToken).ConfigureAwait(false);
            var best = _matcher.FindBest(
                info.Name,
                info.OriginalTitle,
                info.Year,
                IsSeriesItem,
                candidates,
                config.MinimumMatchScore);

            if (best is null)
            {
                _logger.LogDebug(
                    "Sin coincidencia en FilmAffinity para {Label} '{Title}' ({Year}) buscando '{Query}'",
                    ItemKindLabel,
                    info.Name,
                    info.Year,
                    searchTitle);
                continue;
            }

            _logger.LogDebug(
                "FilmAffinity: '{Query}' devuelve {Id} '{Title}' ({Year}) con nota {Rating} y {Votes} votos; se usa la tarjeta",
                searchTitle,
                best.FilmAffinityId,
                best.CleanTitle ?? best.Title,
                best.Year,
                best.Rating,
                best.VoteCount);
            return best.ToDetails();
        }

        return null;
    }

    private RemoteSearchResult ToSearchResult(FilmAffinityFilmDetails details)
    {
        return new RemoteSearchResult
        {
            Name = details.Title,
            ProductionYear = details.Year,
            ImageUrl = details.ThumbnailUrl,
            SearchProviderName = Name,
            ProviderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [ProviderKey] = details.FilmAffinityId ?? string.Empty
            }
        };
    }

    private static string? GetProviderId(IReadOnlyDictionary<string, string>? providerIds)
    {
        if (providerIds is null
            || !providerIds.TryGetValue(ProviderKey, out var id)
            || string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return id.Trim();
    }

    private PluginConfiguration CurrentConfiguration()
        => _configurationProvider() ?? new PluginConfiguration();
}
