using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Models;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Caching;

/// <summary>
/// Entrada serializable de la caché en disco.
/// </summary>
public sealed class FilmAffinityCacheEntry
{
    /// <summary>
    /// Clave completa de la entrada.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Fecha UTC en la que se guardó la entrada.
    /// </summary>
    public DateTimeOffset FetchedAtUtc { get; set; }

    /// <summary>
    /// Indica si la entrada representa un fallo de búsqueda (sin resultados).
    /// </summary>
    public bool IsMiss { get; set; }

    /// <summary>
    /// Ficha de película/serie cacheada.
    /// </summary>
    public FilmAffinityFilmDetails? Film { get; set; }

    /// <summary>
    /// Resultados de búsqueda cacheados.
    /// </summary>
    public List<FilmAffinitySearchResult>? Search { get; set; }
}

/// <summary>
/// Formato del fichero JSON de caché.
/// </summary>
public sealed class FilmAffinityCacheFile
{
    /// <summary>
    /// Versión de esquema que entiende esta build. La 1 guardaba resultados de búsqueda
    /// mal parseados (títulos duplicados, sin nota, IsSeries incorrecto), así que al cargar
    /// un fichero con otra versión se descarta entero.
    /// </summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>
    /// Versión del esquema del fichero. 0/ausente = fichero anterior a la versión de esquema.
    /// Sin inicializador a propósito: System.Text.Json conservaría el valor del inicializador al
    /// deserializar un fichero que no trae la propiedad y aceptaríamos cachés de la v1. Solo se
    /// asigna al escribir el fichero (<see cref="FilmAffinityCache"/>).
    /// </summary>
    public int SchemaVersion { get; set; }

    /// <summary>
    /// Entradas indexadas por clave.
    /// </summary>
    public Dictionary<string, FilmAffinityCacheEntry> Entries { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Caché JSON persistente y thread-safe para FilmAffinity.
/// </summary>
public sealed class FilmAffinityCache
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly object _sync = new();
    private readonly string _filePath;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FilmAffinityCache>? _logger;
    private Dictionary<string, FilmAffinityCacheEntry>? _entries;

    /// <summary>
    /// Inicializa la caché usando la carpeta de datos del plugin.
    /// </summary>
    /// <param name="logger">Logger opcional.</param>
    public FilmAffinityCache(ILogger<FilmAffinityCache> logger)
        : this(DefaultCachePath(), TimeProvider.System, logger)
    {
    }

    /// <summary>
    /// Constructor preferido para el contenedor de dependencias de Jellyfin.
    /// Resuelve la ruta a partir de <see cref="IApplicationPaths"/> si el plugin aún no
    /// tiene carpeta de datos disponible.
    /// </summary>
    /// <param name="applicationPaths">Rutas de la aplicación de Jellyfin.</param>
    /// <param name="timeProvider">Proveedor de tiempo.</param>
    /// <param name="logger">Logger del plugin.</param>
    [ActivatorUtilitiesConstructor]
    public FilmAffinityCache(
        IApplicationPaths applicationPaths,
        TimeProvider timeProvider,
        ILogger<FilmAffinityCache> logger)
        : this(ResolveCachePath(applicationPaths), timeProvider, logger)
    {
    }

    /// <summary>
    /// Inicializa la caché con una ruta explícita (útil para tests).
    /// </summary>
    /// <param name="filePath">Ruta del fichero cache.json.</param>
    /// <param name="timeProvider">Proveedor de tiempo (por defecto el del sistema).</param>
    /// <param name="logger">Logger opcional.</param>
    public FilmAffinityCache(string filePath, TimeProvider? timeProvider = null, ILogger<FilmAffinityCache>? logger = null)
    {
        _filePath = filePath;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>
    /// Ruta del fichero de caché en uso.
    /// </summary>
    public string FilePath => _filePath;

    /// <summary>
    /// Ruta por defecto: {Plugin.DataFolderPath}/cache.json con fallback a un directorio temporal.
    /// </summary>
    /// <returns>Ruta absoluta del fichero de caché.</returns>
    public static string DefaultCachePath()
    {
        try
        {
            var dataFolder = Plugin.Instance?.DataFolderPath;
            if (!string.IsNullOrWhiteSpace(dataFolder))
            {
                return Path.Combine(dataFolder, "cache.json");
            }
        }
        catch (Exception)
        {
            // Plugin.Instance puede fallar si no hay contenedor de Jellyfin; usamos el fallback.
        }

        var fallbackFolder = Path.Combine(Path.GetTempPath(), "jellyfin-filmaffinity");
        return Path.Combine(fallbackFolder, "cache.json");
    }

    /// <summary>
    /// Resuelve la ruta de la caché usando la carpeta de datos del plugin o, si aún no existe,
    /// la carpeta de configuración de plugins de Jellyfin.
    /// </summary>
    /// <param name="applicationPaths">Rutas de la aplicación.</param>
    /// <returns>Ruta absoluta del fichero de caché.</returns>
    public static string ResolveCachePath(IApplicationPaths applicationPaths)
    {
        ArgumentNullException.ThrowIfNull(applicationPaths);

        string? dataFolder = null;
        try
        {
            dataFolder = Plugin.Instance?.DataFolderPath;
        }
        catch (Exception)
        {
            // Sin contenedor de Jellyfin: usamos la ruta de configuración de plugins.
        }

        if (string.IsNullOrWhiteSpace(dataFolder))
        {
            var pluginConfigurations = applicationPaths.PluginConfigurationsPath;
            dataFolder = string.IsNullOrWhiteSpace(pluginConfigurations)
                ? Path.Combine(Path.GetTempPath(), "jellyfin-filmaffinity")
                : Path.Combine(pluginConfigurations, "FilmAffinity");
        }

        return Path.Combine(dataFolder, "cache.json");
    }

    /// <summary>
    /// Intenta obtener una ficha cacheada o, en su defecto, proyectar una tarjeta de búsqueda vigente con ese ID y nota.
    /// </summary>
    /// <param name="locale">Locale de FilmAffinity.</param>
    /// <param name="filmId">Identificador de FilmAffinity.</param>
    /// <param name="ttlDays">Días de validez de la caché (0 desactiva los aciertos).</param>
    /// <param name="details">Ficha cacheada si existe y es válida.</param>
    /// <returns>True si se encontró una entrada válida.</returns>
    public bool TryGetFilm(string locale, string filmId, int ttlDays, out FilmAffinityFilmDetails? details)
    {
        details = null;
        if (string.IsNullOrWhiteSpace(filmId))
        {
            return false;
        }

        // Con TTL 0 se desactivan los aciertos de caché sin borrar ni reescribir el fichero.
        if (ttlDays <= 0)
        {
            return false;
        }

        var trimmedFilmId = filmId.Trim();
        var key = FilmKey(locale, trimmedFilmId);
        var searchPrefix = $"search:{PluginConfiguration.NormalizeLocale(locale)}:";

        lock (_sync)
        {
            var entries = EnsureLoaded();
            if (entries.TryGetValue(key, out var entry) && entry.Film is not null)
            {
                if (!IsExpired(entry, ttlDays))
                {
                    details = entry.Film;
                    return true;
                }

                entries.Remove(key);
                SaveLocked(entries);
            }

            // Si no hay ficha completa pero sí una búsqueda vigente con tarjeta y nota para este ID,
            // se reutiliza para ahorrar una petición HTTP a film{id}.html.
            FilmAffinitySearchResult? bestCard = null;
            var bestFetchedAt = DateTimeOffset.MinValue;
            foreach (var candidateEntry in entries.Values)
            {
                if (!candidateEntry.Key.StartsWith(searchPrefix, StringComparison.Ordinal)
                    || candidateEntry.IsMiss
                    || candidateEntry.Search is not { Count: > 0 }
                    || IsExpired(candidateEntry, ttlDays))
                {
                    continue;
                }

                if (bestCard is not null && candidateEntry.FetchedAtUtc <= bestFetchedAt)
                {
                    continue;
                }

                foreach (var card in candidateEntry.Search)
                {
                    if (card.Rating.HasValue
                        && string.Equals(card.FilmAffinityId?.Trim(), trimmedFilmId, StringComparison.Ordinal))
                    {
                        bestCard = card;
                        bestFetchedAt = candidateEntry.FetchedAtUtc;
                        break;
                    }
                }
            }

            if (bestCard is not null)
            {
                details = bestCard.ToDetails();
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Guarda una ficha en caché.
    /// </summary>
    /// <param name="locale">Locale de FilmAffinity.</param>
    /// <param name="filmId">Identificador de FilmAffinity.</param>
    /// <param name="details">Ficha a guardar.</param>
    /// <param name="ttlDays">Días de validez (solo informativo; se evalúa al leer).</param>
    public void StoreFilm(string locale, string filmId, FilmAffinityFilmDetails details, int ttlDays)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (string.IsNullOrWhiteSpace(filmId))
        {
            return;
        }

        var key = FilmKey(locale, filmId);
        lock (_sync)
        {
            var entries = EnsureLoaded();
            entries[key] = new FilmAffinityCacheEntry
            {
                Key = key,
                FetchedAtUtc = _timeProvider.GetUtcNow(),
                IsMiss = false,
                Film = details
            };

            SaveLocked(entries);
        }
    }

    /// <summary>
    /// Intenta obtener resultados de búsqueda cacheados (incluye fallos negativos).
    /// </summary>
    /// <param name="locale">Locale de FilmAffinity.</param>
    /// <param name="query">Consulta normalizada.</param>
    /// <param name="ttlDays">Días de validez de la caché (0 desactiva los aciertos).</param>
    /// <param name="results">Resultados cacheados (lista vacía para un fallo negativo).</param>
    /// <returns>True si se encontró una entrada válida.</returns>
    public bool TryGetSearch(string locale, string query, int ttlDays, out IReadOnlyList<FilmAffinitySearchResult>? results)
    {
        results = null;
        if (string.IsNullOrWhiteSpace(query))
        {
            return false;
        }

        // Con TTL 0 se desactivan los aciertos de caché sin borrar ni reescribir el fichero.
        if (ttlDays <= 0)
        {
            return false;
        }

        var key = SearchKey(locale, query);
        lock (_sync)
        {
            var entries = EnsureLoaded();
            if (!entries.TryGetValue(key, out var entry) || entry.Search is null)
            {
                return false;
            }

            if (IsExpired(entry, ttlDays))
            {
                entries.Remove(key);
                SaveLocked(entries);
                return false;
            }

            results = entry.Search;
            return true;
        }
    }

    /// <summary>
    /// Guarda resultados de búsqueda en caché.
    /// </summary>
    /// <param name="locale">Locale de FilmAffinity.</param>
    /// <param name="query">Consulta normalizada.</param>
    /// <param name="results">Resultados a guardar.</param>
    /// <param name="ttlDays">Días de validez (solo informativo; se evalúa al leer).</param>
    public void StoreSearch(string locale, string query, IReadOnlyList<FilmAffinitySearchResult> results, int ttlDays)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (string.IsNullOrWhiteSpace(query))
        {
            return;
        }

        StoreSearchEntry(locale, query, results.ToList(), results.Count == 0);
    }

    /// <summary>
    /// Guarda un fallo de búsqueda (sin resultados) con TTL corto (máximo 24 horas).
    /// </summary>
    /// <param name="locale">Locale de FilmAffinity.</param>
    /// <param name="query">Consulta normalizada.</param>
    /// <param name="ttlDays">Días de validez configurados.</param>
    public void StoreSearchMiss(string locale, string query, int ttlDays)
    {
        StoreSearchEntry(locale, query, [], isMiss: true);
    }

    /// <summary>
    /// Elimina todas las entradas y el fichero de caché.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _entries = new Dictionary<string, FilmAffinityCacheEntry>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(_filePath))
                {
                    File.Delete(_filePath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger?.LogWarning(ex, "No se pudo borrar la caché de FilmAffinity en {Path}", _filePath);
            }
        }
    }

    /// <summary>
    /// Fuerza la recarga desde disco en la siguiente operación.
    /// </summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            _entries = null;
        }
    }

    private static string FilmKey(string locale, string filmId)
        => $"film:{PluginConfiguration.NormalizeLocale(locale)}:{filmId.Trim()}";

    private static string SearchKey(string locale, string query)
        => $"search:{PluginConfiguration.NormalizeLocale(locale)}:{query.Trim().ToLowerInvariant()}";

    private bool IsExpired(FilmAffinityCacheEntry entry, int ttlDays)
    {
        if (ttlDays <= 0)
        {
            return true;
        }

        // Los fallos negativos caducan antes: como máximo 24 horas.
        var effectiveDays = entry.IsMiss ? Math.Min(ttlDays, 1) : ttlDays;
        var age = _timeProvider.GetUtcNow() - entry.FetchedAtUtc;
        return age > TimeSpan.FromDays(effectiveDays);
    }

    private void StoreSearchEntry(string locale, string query, List<FilmAffinitySearchResult> results, bool isMiss)
    {
        var key = SearchKey(locale, query);
        lock (_sync)
        {
            var entries = EnsureLoaded();
            entries[key] = new FilmAffinityCacheEntry
            {
                Key = key,
                FetchedAtUtc = _timeProvider.GetUtcNow(),
                IsMiss = isMiss,
                Search = results
            };

            SaveLocked(entries);
        }
    }

    private Dictionary<string, FilmAffinityCacheEntry> EnsureLoaded()
    {
        if (_entries is not null)
        {
            return _entries;
        }

        _entries = new Dictionary<string, FilmAffinityCacheEntry>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(_filePath))
            {
                return _entries;
            }

            var json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return _entries;
            }

            var file = JsonSerializer.Deserialize<FilmAffinityCacheFile>(json, SerializerOptions);
            if (file is null || file.SchemaVersion != FilmAffinityCacheFile.CurrentSchemaVersion)
            {
                _logger?.LogInformation(
                    "Caché de FilmAffinity en {Path} con versión de esquema {Version} (se espera {Expected}); se descarta entera y se empieza de cero",
                    _filePath,
                    file?.SchemaVersion ?? 0,
                    FilmAffinityCacheFile.CurrentSchemaVersion);
                return _entries;
            }

            if (file.Entries is not null)
            {
                _entries = new Dictionary<string, FilmAffinityCacheEntry>(file.Entries, StringComparer.Ordinal);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger?.LogWarning(ex, "Caché de FilmAffinity corrupta o ilegible en {Path}; se empieza de cero", _filePath);
            _entries = new Dictionary<string, FilmAffinityCacheEntry>(StringComparer.Ordinal);
        }

        return _entries;
    }

    private void SaveLocked(Dictionary<string, FilmAffinityCacheEntry> entries)
    {
        string? tempPath = null;
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var payload = new FilmAffinityCacheFile
            {
                SchemaVersion = FilmAffinityCacheFile.CurrentSchemaVersion,
                Entries = entries
            };
            var json = JsonSerializer.Serialize(payload, SerializerOptions);

            // Escritura atómica: fichero temporal + replace/move.
            tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);

            if (File.Exists(_filePath))
            {
                try
                {
                    File.Replace(tempPath, _filePath, null);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Move(tempPath, _filePath, overwrite: true);
                }
                catch (IOException)
                {
                    File.Move(tempPath, _filePath, overwrite: true);
                }
            }
            else
            {
                File.Move(tempPath, _filePath, overwrite: true);
            }

            tempPath = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "No se pudo escribir la caché de FilmAffinity en {Path}", _filePath);
        }
        finally
        {
            if (tempPath is not null)
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger?.LogDebug(ex, "No se pudo borrar el fichero temporal de caché {Path}", tempPath);
                }
            }
        }
    }
}
