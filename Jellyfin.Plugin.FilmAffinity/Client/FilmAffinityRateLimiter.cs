using Jellyfin.Plugin.FilmAffinity.Configuration;

namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Limitador thread-safe de peticiones a FilmAffinity con jitter y circuit breaker.
/// </summary>
public sealed class FilmAffinityRateLimiter : IDisposable
{
    /// <summary>
    /// Número de bloqueos consecutivos que abre el circuit breaker.
    /// </summary>
    public const int BlockThreshold = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly TimeProvider _timeProvider;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly Random _random;
    private readonly Func<PluginConfiguration> _configurationProvider;

    private DateTimeOffset _lastRequestAt;
    private bool _hasSentRequest;
    private DateTimeOffset? _circuitOpenUntil;
    private int _consecutiveBlocks;

    /// <summary>
    /// Inicializa el limitador.
    /// </summary>
    /// <param name="timeProvider">Proveedor de tiempo (inyectable en tests).</param>
    /// <param name="delayAsync">Implementación del retardo (por defecto Task.Delay con TimeProvider).</param>
    /// <param name="random">Fuente de aleatoriedad para el jitter (por defecto Random.Shared).</param>
    /// <param name="configurationProvider">Acceso a la configuración del plugin.</param>
    public FilmAffinityRateLimiter(
        TimeProvider timeProvider,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
        Random? random = null,
        Func<PluginConfiguration>? configurationProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _delayAsync = delayAsync ?? ((delay, ct) => Task.Delay(delay, _timeProvider, ct));
        _random = random ?? Random.Shared;
        _configurationProvider = configurationProvider ?? (() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
    }

    /// <summary>
    /// Fecha UTC hasta la que el circuit breaker permanece abierto (null si está cerrado).
    /// </summary>
    public DateTimeOffset? CircuitOpenUntil
    {
        get
        {
            lock (_stateLock)
            {
                return _circuitOpenUntil;
            }
        }
    }

    /// <summary>
    /// Número de bloqueos consecutivos registrados.
    /// </summary>
    public int ConsecutiveBlocks
    {
        get
        {
            lock (_stateLock)
            {
                return _consecutiveBlocks;
            }
        }
    }

    /// <summary>
    /// Lanza <see cref="FilmAffinityBlockedException"/> si el circuit breaker está abierto.
    /// </summary>
    /// <exception cref="FilmAffinityBlockedException">El circuito está abierto.</exception>
    public void EnsureCircuitClosed()
    {
        lock (_stateLock)
        {
            var openUntil = _circuitOpenUntil;
            if (openUntil is null)
            {
                return;
            }

            var now = _timeProvider.GetUtcNow();
            if (now >= openUntil.Value)
            {
                _circuitOpenUntil = null;
                _consecutiveBlocks = 0;
                return;
            }

            throw new FilmAffinityBlockedException(
                "El circuit breaker de FilmAffinity está abierto; no se harán peticiones hasta que expire el enfriamiento.")
            {
                RetryAfter = openUntil.Value - now
            };
        }
    }

    /// <summary>
    /// Espera el turno de petición aplicando el retardo configurado más un jitter del 0-30%.
    /// </summary>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task WaitForTurnAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCircuitClosed();

            if (_hasSentRequest)
            {
                var config = _configurationProvider() ?? new PluginConfiguration();
                var baseDelay = config.RequestDelay;
                var jitter = 1.0 + (_random.NextDouble() * 0.30);
                var required = TimeSpan.FromMilliseconds(baseDelay.TotalMilliseconds * jitter);
                var elapsed = _timeProvider.GetUtcNow() - _lastRequestAt;

                if (elapsed < required)
                {
                    await _delayAsync(required - elapsed, cancellationToken).ConfigureAwait(false);
                }
            }

            _hasSentRequest = true;
            _lastRequestAt = _timeProvider.GetUtcNow();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Registra una petición correcta y reinicia el contador de bloqueos.
    /// </summary>
    public void ReportSuccess()
    {
        lock (_stateLock)
        {
            _consecutiveBlocks = 0;
        }
    }

    /// <summary>
    /// Registra un bloqueo. Abre el circuit breaker al alcanzar <see cref="BlockThreshold"/>.
    /// </summary>
    public void ReportBlock()
    {
        lock (_stateLock)
        {
            _consecutiveBlocks++;
            if (_consecutiveBlocks < BlockThreshold)
            {
                return;
            }

            var config = _configurationProvider() ?? new PluginConfiguration();
            var cooldown = TimeSpan.FromMinutes(config.CircuitBreakerCooldownMinutes);
            _circuitOpenUntil = _timeProvider.GetUtcNow() + cooldown;
            _consecutiveBlocks = 0;
        }
    }

    /// <summary>
    /// Reinicia completamente el estado del limitador (bloqueos y circuito).
    /// </summary>
    public void Reset()
    {
        lock (_stateLock)
        {
            _consecutiveBlocks = 0;
            _circuitOpenUntil = null;
        }

        _hasSentRequest = false;
        _lastRequestAt = default;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _gate.Dispose();
    }
}
