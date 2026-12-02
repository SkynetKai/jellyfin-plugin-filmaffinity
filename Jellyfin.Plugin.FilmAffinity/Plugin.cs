using System.Globalization;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.FilmAffinity;

/// <summary>
/// Plugin principal de FilmAffinity.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// GUID estable del plugin. Debe coincidir con build.yaml, manifest.json y configPage.html.
    /// </summary>
    public static readonly Guid PluginId = Guid.Parse("b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40");

    /// <summary>
    /// Instancia activa del plugin (puede ser null en tests o fuera de Jellyfin).
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <summary>
    /// Inicializa una nueva instancia del plugin.
    /// </summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "FilmAffinity";

    /// <inheritdoc />
    public override string Description =>
        "Añade la puntuación de FilmAffinity y el identificador externo a películas y series sin sobrescribir el resto de metadatos.";

    /// <inheritdoc />
    public override Guid Id => PluginId;

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = "FilmAffinity",
                DisplayName = "FilmAffinity",
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace),
                MenuIcon = "movie"
            }
        };
    }
}
