using Jellyfin.Plugin.FilmAffinity.Client;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.FilmAffinity.Providers;

/// <summary>
/// Identificador externo de FilmAffinity para películas.
/// </summary>
public sealed class FilmAffinityMovieExternalId : IExternalId
{
    /// <inheritdoc />
    public string ProviderName => "FilmAffinity";

    /// <inheritdoc />
    public string Key => "FilmAffinity";

    /// <inheritdoc />
    public ExternalIdMediaType? Type => ExternalIdMediaType.Movie;

    /// <inheritdoc />
    public string? UrlFormatString => null;

    /// <inheritdoc />
    public bool Supports(IHasProviderIds item) => item is Movie;
}

/// <summary>
/// Identificador externo de FilmAffinity para series.
/// </summary>
public sealed class FilmAffinitySeriesExternalId : IExternalId
{
    /// <inheritdoc />
    public string ProviderName => "FilmAffinity";

    /// <inheritdoc />
    public string Key => "FilmAffinity";

    /// <inheritdoc />
    public ExternalIdMediaType? Type => ExternalIdMediaType.Series;

    /// <inheritdoc />
    public string? UrlFormatString => null;

    /// <inheritdoc />
    public bool Supports(IHasProviderIds item) => item is Series;
}

/// <summary>
/// Genera enlaces externos a FilmAffinity usando el locale configurado.
/// </summary>
public sealed class FilmAffinityExternalUrlProvider : IExternalUrlProvider
{
    private const string BaseUrl = "https://www.filmaffinity.com";

    private readonly Func<Configuration.PluginConfiguration> _configurationProvider;

    /// <summary>
    /// Inicializa el proveedor de URLs externas.
    /// </summary>
    /// <param name="configurationProvider">Acceso opcional a la configuración (inyectable en tests).</param>
    public FilmAffinityExternalUrlProvider(Func<Configuration.PluginConfiguration>? configurationProvider = null)
    {
        _configurationProvider = configurationProvider
            ?? (() => Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration());
    }

    /// <inheritdoc />
    public string Name => "FilmAffinity";

    /// <inheritdoc />
    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!item.ProviderIds.TryGetValue("FilmAffinity", out var id) || string.IsNullOrWhiteSpace(id))
        {
            yield break;
        }

        var normalizedId = FilmAffinityClient.NormalizeFilmId(id);
        if (normalizedId is null)
        {
            yield break;
        }

        var locale = Configuration.PluginConfiguration.NormalizeLocale((_configurationProvider() ?? new Configuration.PluginConfiguration()).Locale);
        yield return $"{BaseUrl}/{locale}/film{normalizedId}.html";
    }
}
