namespace Jellyfin.Plugin.FilmAffinity.Tests.Fakes;

/// <summary>
/// TimeProvider controlable para tests de caché y circuit breaker.
/// </summary>
public sealed class FakeTimeProvider : TimeProvider
{
    /// <summary>
    /// Inicializa el proveedor con una fecha concreta.
    /// </summary>
    public FakeTimeProvider(DateTimeOffset utcNow)
    {
        UtcNow = utcNow;
    }

    /// <summary>
    /// Hora UTC actual simulada.
    /// </summary>
    public DateTimeOffset UtcNow { get; private set; }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => UtcNow;

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <summary>
    /// Avanza el reloj simulado.
    /// </summary>
    public void Advance(TimeSpan delta) => UtcNow += delta;
}
