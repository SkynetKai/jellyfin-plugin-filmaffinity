using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Providers;

/// <summary>
/// Proveedor de metadatos de FilmAffinity para películas.
/// </summary>
public sealed class FilmAffinityMovieProvider : FilmAffinityProviderBase<Movie, MovieInfo>
{
    /// <summary>
    /// Inicializa el proveedor de películas.
    /// </summary>
    public FilmAffinityMovieProvider(
        IFilmAffinityClient client,
        FilmAffinityMatcher matcher,
        IHttpClientFactory httpClientFactory,
        ILogger<FilmAffinityMovieProvider> logger,
        Func<PluginConfiguration>? configurationProvider = null)
        : base(client, matcher, httpClientFactory, logger, configurationProvider)
    {
    }

    /// <inheritdoc />
    protected override bool IsSeriesItem => false;

    /// <inheritdoc />
    protected override string ItemKindLabel => "película";
}
