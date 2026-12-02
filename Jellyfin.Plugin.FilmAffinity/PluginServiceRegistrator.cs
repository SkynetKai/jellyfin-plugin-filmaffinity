using System.Net;
using System.Net.Http;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jellyfin.Plugin.FilmAffinity;

/// <summary>
/// Registro de servicios del plugin en el contenedor de Jellyfin.
/// Los proveedores y la tarea programada se descubren automáticamente por Jellyfin.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.TryAddSingleton(TimeProvider.System);

        // FilmAffinity (Cloudflare) responde 403 a HTTP/2 desde servidores Linux: con HTTP/1.1
        // la misma petición devuelve 200, así que el cliente de FilmAffinity se fuerza a HTTP/1.1.
        serviceCollection
            .AddHttpClient(FilmAffinityClient.HttpClientName)
            .ConfigureHttpClient(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestVersion = HttpVersion.Version11;
                client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            });

        serviceCollection
            .AddHttpClient(FilmAffinityClient.FlareSolverrClientName)
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(120))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            });

        serviceCollection.AddSingleton<FilmAffinityCache>();
        serviceCollection.AddSingleton<FilmAffinityRateLimiter>();
        serviceCollection.AddSingleton<FilmAffinityHtmlParser>();
        serviceCollection.AddSingleton<FilmAffinityMatcher>();
        serviceCollection.AddSingleton<IFilmAffinityClient, FilmAffinityClient>();
    }
}
