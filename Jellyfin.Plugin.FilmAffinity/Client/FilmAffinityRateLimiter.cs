using Jellyfin.Plugin.FilmAffinity.Configuration;

namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Limitador thread-safe de peticiones a FilmAffinity con jitter, presupuesto horario y circuit breaker.
/// </summary>
public sealed class FilmAffinityRateLimiter : IDisposable
{
    /// <summary>
    /// Número de bloqueos no explícitos consecutivos (timeouts o fallos de FlareSolverr) que abre el circuit breaker.
    /// </summary>
    public const int BlockThreshold = 3;

    /// <summary>
    /// Tope máximo de enfriamiento del circuit breaker con backoff progresivo.
    /// </summary>
    public static readonly TimeSpan MaxCircuitBreakerCooldown = TimeSpan.FromHours(24);

    /// <summary>
    /// Ventana móvil del límite global de peticiones por hora.
    /// </summary>
    public static readonly TimeSpan HourlyWindow = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly TimeProvider _timeProvider;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly Random _random;
    private readonly Func<PluginConfiguration> _configurationProvider;
    private readonly Queue<DateTimeOffset> _requestTimestamps = new();

    private DateTimeOffset _lastRequestAt;
    private bool _hasSentRequest;
    private DateTimeOffset? _circuitOpenUntil;
    private int _consecutiveBlocks;
    private int _consecutiveCircuitOpens;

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

    internal TimeProvider TimeProvider => _timeProvider;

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
    /// Número de bloqueos consecutivos registrados desde la última apertura o petición correcta.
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
    /// Número de aperturas consecutivas del circuit breaker sin una petición correcta intermedia.
    /// </summary>
    public int ConsecutiveCircuitOpens
    {
        get
        {
            lock (_stateLock)
            {
                return _consecutiveCircuitOpens;
            }
        }
    }

    /// <summary>
    /// Número de peticiones salientes registradas dentro de la ventana móvil actual de 1 hora.
    /// </summary>
    public int RequestsInCurrentWindow
    {
        get
        {
            lock (_stateLock)
            {
                PruneExpiredTimestampsLocked(_timeProvider.GetUtcNow());
                return _requestTimestamps.Count;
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
    /// Espera el turno de petición aplicando presupuesto horario, circuit breaker y retardo con jitter del 0-30%.
    /// </summary>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task WaitForTurnAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureCircuitClosed();

            var config = _configurationProvider() ?? new PluginConfiguration();
            EnsureHourlyBudgetAvailable(config);

            if (_hasSentRequest)
            {
                var baseDelay = config.RequestDelay;
                var jitter = 1.0 + (_random.NextDouble() * 0.30);
                var required = TimeSpan.FromMilliseconds(baseDelay.TotalMilliseconds * jitter);
                var elapsed = _timeProvider.GetUtcNow() - _lastRequestAt;

                if (elapsed < required)
                {
                    await _delayAsync(required - elapsed, cancellationToken).ConfigureAwait(false);
                }
            }

            EnsureCircuitClosed();

            config = _configurationProvider() ?? new PluginConfiguration();
            lock (_stateLock)
            {
                var now = _timeProvider.GetUtcNow();
                EnsureHourlyBudgetAvailableLocked(config, now);
                _requestTimestamps.Enqueue(now);
                _hasSentRequest = true;
                _lastRequestAt = now;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Registra una petición correcta y reinicia los contadores de bloqueos y backoff.
    /// </summary>
    public void ReportSuccess()
    {
        lock (_stateLock)
        {
            _consecutiveBlocks = 0;
            _consecutiveCircuitOpens = 0;
        }
    }

    /// <summary>
    /// Registra un bloqueo. Abre el circuit breaker al instante si <paramref name="openImmediately"/> es true
    /// o al alcanzar <see cref="BlockThreshold"/> en fallos transitorios, aplicando backoff progresivo.
    /// </summary>
    /// <param name="retryAfter">Tiempo solicitado por el servidor (p. ej. cabecera Retry-After), si existe.</param>
    /// <param name="openImmediately">True para bloqueos explícitos (403/429/503/reto Cloudflare).</param>
    /// <returns>Duración aplicada si se abrió el circuit breaker; null si solo se incrementó el contador.</returns>
    public TimeSpan? ReportBlock(TimeSpan? retryAfter = null, bool openImmediately = false)
    {
        lock (_stateLock)
        {
            _consecutiveBlocks++;
            if (!openImmediately && _consecutiveBlocks < BlockThreshold)
            {
                return null;
            }

            _consecutiveCircuitOpens++;
            var config = _configurationProvider() ?? new PluginConfiguration();
            var baseMinutes = Math.Max(1, config.CircuitBreakerCooldownMinutes);
            var multiplier = 1 << Math.Min(_consecutiveCircuitOpens - 1, 4);
            var cooldown = TimeSpan.FromMinutes((double)baseMinutes * multiplier);

            if (retryAfter.HasValue && retryAfter.Value > cooldown)
            {
                cooldown = retryAfter.Value;
            }

            if (cooldown > MaxCircuitBreakerCooldown)
            {
                cooldown = MaxCircuitBreakerCooldown;
            }

            _circuitOpenUntil = _timeProvider.GetUtcNow() + cooldown;
            _consecutiveBlocks = 0;
            return cooldown;
        }
    }

    /// <summary>
    /// Reinicia completamente el estado del limitador (bloqueos, backoff, ventana horaria y circuito).
    /// </summary>
    public void Reset()
    {
        lock (_stateLock)
        {
            _consecutiveBlocks = 0;
            _consecutiveCircuitOpens = 0;
            _circuitOpenUntil = null;
            _requestTimestamps.Clear();
            _hasSentRequest = false;
            _lastRequestAt = default;
        }
    }

    private void EnsureHourlyBudgetAvailable(PluginConfiguration config)
    {
        lock (_stateLock)
        {
            EnsureHourlyBudgetAvailableLocked(config, _timeProvider.GetUtcNow());
        }
    }

    private void EnsureHourlyBudgetAvailableLocked(PluginConfiguration config, DateTimeOffset now)
    {
        PruneExpiredTimestampsLocked(now);
        if (config.MaxRequestsPerHour <= 0 || _requestTimestamps.Count < config.MaxRequestsPerHour)
        {
            return;
        }

        var retryAfter = (_requestTimestamps.Peek() + HourlyWindow) - now;
        if (retryAfter < TimeSpan.FromSeconds(1))
        {
            retryAfter = TimeSpan.FromSeconds(1);
        }

        throw new FilmAffinityBlockedException(
            $"Se ha alcanzado el límite global de {config.MaxRequestsPerHour} peticiones por hora a FilmAffinity.")
        {
            RetryAfter = retryAfter,
            IsLocalBudgetLimit = true
        };
    }

    private void PruneExpiredTimestampsLocked(DateTimeOffset now)
    {
        while (_requestTimestamps.Count > 0 && now - _requestTimestamps.Peek() >= HourlyWindow)
        {
            _requestTimestamps.Dequeue();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _gate.Dispose();
    }
}
