namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Se lanza cuando FilmAffinity bloquea las peticiones (anti-bot/Cloudflare)
/// o cuando el circuit breaker está abierto.
/// </summary>
public sealed class FilmAffinityBlockedException : Exception
{
    /// <summary>
    /// Inicializa una nueva instancia de la excepción.
    /// </summary>
    public FilmAffinityBlockedException()
        : base("FilmAffinity ha bloqueado la petición (posible protección anti-bot).")
    {
    }

    /// <summary>
    /// Inicializa una nueva instancia de la excepción.
    /// </summary>
    /// <param name="message">Mensaje descriptivo.</param>
    public FilmAffinityBlockedException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Inicializa una nueva instancia de la excepción.
    /// </summary>
    /// <param name="message">Mensaje descriptivo.</param>
    /// <param name="innerException">Excepción interna.</param>
    public FilmAffinityBlockedException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Tiempo restante de bloqueo, si se conoce.
    /// </summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>
    /// True cuando el freno procede del presupuesto horario local (<c>MaxRequestsPerHour</c>)
    /// y no de un bloqueo externo de FilmAffinity/Cloudflare.
    /// </summary>
    public bool IsLocalBudgetLimit { get; init; }
}
