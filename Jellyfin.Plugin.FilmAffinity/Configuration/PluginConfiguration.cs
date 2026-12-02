using System.Text.Json.Serialization;
using System.Xml.Serialization;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.FilmAffinity.Configuration;

/// <summary>
/// Modo de uso de FlareSolverr para saltar los bloqueos anti-bot de FilmAffinity.
/// </summary>
public enum FlareSolverrMode
{
    /// <summary>
    /// Nunca usar FlareSolverr.
    /// </summary>
    Disabled = 0,

    /// <summary>
    /// Intentar primero la petición directa y usar FlareSolverr solo si hay bloqueo.
    /// </summary>
    Fallback = 1,

    /// <summary>
    /// Usar siempre FlareSolverr para todas las peticiones.
    /// </summary>
    Always = 2
}

/// <summary>
/// Configuración del plugin FilmAffinity.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Locales de FilmAffinity soportados.
    /// </summary>
    public static readonly string[] AllowedLocales = ["es", "en", "ar", "mx", "cl", "co", "uy", "pe", "ec", "ve"];

    private static readonly TimeSpan DefaultRequestDelay = TimeSpan.FromMilliseconds(1500);

    private string _locale = "es";
    private int _requestDelayMs = 1500;
    private int _cacheTtlDays = 7;
    private int _minimumVotes;
    private double _minimumMatchScore = 0.72;
    private string _flareSolverrUrl = string.Empty;
    private int _flareSolverrTimeoutMs = 60000;
    private int _circuitBreakerCooldownMinutes = 15;
    private bool _enableScheduledTask = true;
    private int _scheduledTaskMaxRequestsPerRun;

    /// <summary>
    /// Locale usado en las URLs de FilmAffinity (es, en, mx, ...). Por defecto "es".
    /// </summary>
    public string Locale
    {
        get => _locale;
        set => _locale = NormalizeLocale(value);
    }

    /// <summary>
    /// Retardo mínimo en milisegundos entre peticiones HTTP consecutivas (>= 250).
    /// </summary>
    public int RequestDelayMs
    {
        get => _requestDelayMs;
        set => _requestDelayMs = Math.Max(250, value);
    }

    /// <summary>
    /// Días que se mantiene la caché en disco. 0 desactiva la reutilización de caché.
    /// </summary>
    public int CacheTtlDays
    {
        get => _cacheTtlDays;
        set => _cacheTtlDays = Math.Max(0, value);
    }

    /// <summary>
    /// Número mínimo de votos para aceptar una puntuación de FilmAffinity (>= 0).
    /// </summary>
    public int MinimumVotes
    {
        get => _minimumVotes;
        set => _minimumVotes = Math.Max(0, value);
    }

    /// <summary>
    /// Puntuación mínima del motor de coincidencias (0.1 - 1.0).
    /// </summary>
    public double MinimumMatchScore
    {
        get => _minimumMatchScore;
        set => _minimumMatchScore = Math.Clamp(value, 0.1, 1.0);
    }

    /// <summary>
    /// URL base del servicio FlareSolverr (por ejemplo http://localhost:8191).
    /// </summary>
    public string FlareSolverrUrl
    {
        get => _flareSolverrUrl;
        set => _flareSolverrUrl = (value ?? string.Empty).Trim();
    }

    /// <summary>
    /// Modo de uso de FlareSolverr.
    /// </summary>
    public FlareSolverrMode FlareSolverrMode { get; set; } = FlareSolverrMode.Fallback;

    /// <summary>
    /// Timeout en milisegundos para las peticiones a FlareSolverr (>= 5000).
    /// </summary>
    public int FlareSolverrTimeoutMs
    {
        get => _flareSolverrTimeoutMs;
        set => _flareSolverrTimeoutMs = Math.Max(5000, value);
    }

    /// <summary>
    /// Minutos que el circuit breaker permanece abierto tras bloqueos repetidos (>= 1).
    /// </summary>
    public int CircuitBreakerCooldownMinutes
    {
        get => _circuitBreakerCooldownMinutes;
        set => _circuitBreakerCooldownMinutes = Math.Max(1, value);
    }

    /// <summary>
    /// Activa la tarea programada de refresco de puntuaciones.
    /// </summary>
    public bool EnableScheduledTask
    {
        get => _enableScheduledTask;
        set => _enableScheduledTask = value;
    }

    /// <summary>
    /// Máximo de peticiones a FilmAffinity por ejecución de la tarea (0 = sin límite).
    /// Los elementos servidos desde caché no consumen cupo.
    /// </summary>
    public int ScheduledTaskMaxRequestsPerRun
    {
        get => _scheduledTaskMaxRequestsPerRun;
        set => _scheduledTaskMaxRequestsPerRun = Math.Max(0, value);
    }

    /// <summary>
    /// Retardo mínimo efectivo entre peticiones, ya validado.
    /// No debe serializarse: es un valor derivado de <see cref="RequestDelayMs"/>.
    /// </summary>
    [XmlIgnore]
    [JsonIgnore]
    public TimeSpan RequestDelay => TimeSpan.FromMilliseconds(Math.Max(250, _requestDelayMs));

    /// <summary>
    /// Normaliza y valida un locale de FilmAffinity.
    /// </summary>
    /// <param name="locale">Locale solicitado.</param>
    /// <returns>Locale válido; "es" si el valor no es válido.</returns>
    public static string NormalizeLocale(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
        {
            return "es";
        }

        var normalized = locale.Trim().ToLowerInvariant();
        return AllowedLocales.Contains(normalized, StringComparer.Ordinal) ? normalized : "es";
    }

    /// <summary>
    /// Devuelve una configuración normalizada (con los límites aplicados).
    /// </summary>
    /// <returns>Copia normalizada de esta configuración.</returns>
    public PluginConfiguration Normalize()
    {
        return new PluginConfiguration
        {
            Locale = Locale,
            RequestDelayMs = RequestDelayMs,
            CacheTtlDays = CacheTtlDays,
            MinimumVotes = MinimumVotes,
            MinimumMatchScore = MinimumMatchScore,
            FlareSolverrUrl = FlareSolverrUrl,
            FlareSolverrMode = FlareSolverrMode,
            FlareSolverrTimeoutMs = FlareSolverrTimeoutMs,
            CircuitBreakerCooldownMinutes = CircuitBreakerCooldownMinutes,
            EnableScheduledTask = EnableScheduledTask,
            ScheduledTaskMaxRequestsPerRun = ScheduledTaskMaxRequestsPerRun
        };
    }

    /// <summary>
    /// Retardo por defecto (útil para diagnósticos y tests).
    /// </summary>
    internal static TimeSpan GetDefaultRequestDelay() => DefaultRequestDelay;
}
