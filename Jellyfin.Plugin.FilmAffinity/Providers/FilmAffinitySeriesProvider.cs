using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Providers;

/// <summary>
/// Proveedor de metadatos de FilmAffinity para series (nivel de serie).
/// </summary>
public sealed class FilmAffinitySeriesProvider : FilmAffinityProviderBase<Series, SeriesInfo>
{
    /// <summary>
    /// Inicializa el proveedor de series.
    /// </summary>
    public FilmAffinitySeriesProvider(
        IFilmAffinityClient client,
        FilmAffinityMatcher matcher,
        IHttpClientFactory httpClientFactory,
        ILogger<FilmAffinitySeriesProvider> logger,
        Func<PluginConfiguration>? configurationProvider = null)
        : base(client, matcher, httpClientFactory, logger, configurationProvider)
    {
    }

    /// <inheritdoc />
    protected override bool IsSeriesItem => true;

    /// <inheritdoc />
    protected override string ItemKindLabel => "serie";
}
