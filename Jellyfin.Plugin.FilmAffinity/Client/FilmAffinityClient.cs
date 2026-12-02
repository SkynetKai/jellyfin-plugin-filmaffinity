using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Cliente HTTP de FilmAffinity con detección de bloqueos, caché en disco,
/// limitador de peticiones y soporte de FlareSolverr.
/// </summary>
public sealed class FilmAffinityClient : IFilmAffinityClient
{
    /// <summary>
    /// Nombre del HttpClient configurado para FilmAffinity.
    /// </summary>
    public const string HttpClientName = "FilmAffinity";

    /// <summary>
    /// Nombre del HttpClient configurado para FlareSolverr.
    /// </summary>
    public const string FlareSolverrClientName = "FlareSolverr";

    /// <summary>
    /// URL base de FilmAffinity.
    /// </summary>
    public const string BaseUrl = "https://www.filmaffinity.com";

    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36";

    private const string BrowserAccept =
        "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly FilmAffinityCache _cache;
    private readonly FilmAffinityRateLimiter _rateLimiter;
    private readonly FilmAffinityHtmlParser _parser;
    private readonly ILogger<FilmAffinityClient> _logger;
    private readonly Func<PluginConfiguration> _configurationProvider;
    private long _networkRequestCount;

    /// <summary>
    /// Inicializa el cliente.
    /// </summary>
    public FilmAffinityClient(
        IHttpClientFactory httpClientFactory,
        FilmAffinityCache cache,
        FilmAffinityRateLimiter rateLimiter,
        FilmAffinityHtmlParser parser,
        ILogger<FilmAffinityClient> logger,
        Func<PluginConfiguration>? configurationProvider = null)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _rateLimiter = rateLimiter;
        _parser = parser;
        _logger = logger;
        _configurationProvider = configurationProvider ?? (() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
    }

    /// <inheritdoc />
    public long NetworkRequestCount => Interlocked.Read(ref _networkRequestCount);

    /// <inheritdoc />
    public async Task<FilmAffinityFilmDetails?> GetFilmDetailsAsync(string filmAffinityId, CancellationToken cancellationToken)
    {
        var config = CurrentConfiguration();
        var id = NormalizeFilmId(filmAffinityId);
        if (id is null)
        {
            return null;
        }

        if (_cache.TryGetFilm(config.Locale, id, config.CacheTtlDays, out var cached) && cached is not null)
        {
            _logger.LogDebug("Ficha de FilmAffinity {Id} servida desde caché", id);
            return cached;
        }

        var url = BuildFilmUrl(config.Locale, id);
        var html = await FetchHtmlAsync(url, config, cancellationToken).ConfigureAwait(false);
        var details = _parser.ParseFilmPage(html, id);
        if (details is null)
        {
            _logger.LogDebug("No se pudo parsear la ficha de FilmAffinity {Url}", url);
            return null;
        }

        details.FilmAffinityId = NormalizeFilmId(details.FilmAffinityId) ?? id;
        _cache.StoreFilm(config.Locale, id, details, config.CacheTtlDays);
        return details;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FilmAffinitySearchResult>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var config = CurrentConfiguration();
        var trimmed = query?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return [];
        }

        if (_cache.TryGetSearch(config.Locale, trimmed, config.CacheTtlDays, out var cached) && cached is not null)
        {
            _logger.LogDebug("Búsqueda de FilmAffinity '{Query}' servida desde caché", trimmed);
            return cached;
        }

        var url = BuildSearchUrl(config.Locale, trimmed);
        var html = await FetchHtmlAsync(url, config, cancellationToken).ConfigureAwait(false);
        var results = _parser.ParseSearchResults(html);
        _cache.StoreSearch(config.Locale, trimmed, results, config.CacheTtlDays);
        return results;
    }

    /// <summary>
    /// Construye la URL de una ficha de FilmAffinity.
    /// </summary>
    public static string BuildFilmUrl(string locale, string filmAffinityId)
        => $"{BaseUrl}/{PluginConfiguration.NormalizeLocale(locale)}/film{NormalizeFilmId(filmAffinityId) ?? filmAffinityId.Trim()}.html";

    /// <summary>
    /// Construye la URL de búsqueda de FilmAffinity.
    /// </summary>
    public static string BuildSearchUrl(string locale, string query)
        => $"{BaseUrl}/{PluginConfiguration.NormalizeLocale(locale)}/search.php?stext={Uri.EscapeDataString(query.Trim())}&stype=title";

    /// <summary>
    /// Normaliza un identificador de FilmAffinity (extrae los dígitos de "film123456.html", etc.).
    /// </summary>
    /// <param name="value">Valor de entrada.</param>
    /// <returns>Identificador numérico o null si no es válido.</returns>
    public static string? NormalizeFilmId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        var digits = new StringBuilder(trimmed.Length);
        foreach (var c in trimmed)
        {
            if (char.IsDigit(c))
            {
                digits.Append(c);
            }
        }

        return digits.Length == 0 ? null : digits.ToString();
    }

    /// <summary>
    /// Cabecera Accept-Language adecuada para un locale de FilmAffinity.
    /// </summary>
    public static string BuildAcceptLanguage(string locale)
    {
        var normalized = PluginConfiguration.NormalizeLocale(locale);
        return normalized switch
        {
            "en" => "en-US,en;q=0.9",
            "ar" => "es-AR,es;q=0.9,en;q=0.8",
            "mx" => "es-MX,es;q=0.9,en;q=0.8",
            "cl" => "es-CL,es;q=0.9,en;q=0.8",
            "co" => "es-CO,es;q=0.9,en;q=0.8",
            "uy" => "es-UY,es;q=0.9,en;q=0.8",
            "pe" => "es-PE,es;q=0.9,en;q=0.8",
            "ec" => "es-EC,es;q=0.9,en;q=0.8",
            "ve" => "es-VE,es;q=0.9,en;q=0.8",
            _ => "es-ES,es;q=0.9,en;q=0.8"
        };
    }

    /// <summary>
    /// Normaliza la URL de FlareSolverr añadiendo el esquema y el sufijo /v1 si faltan.
    /// </summary>
    /// <param name="url">URL configurada.</param>
    /// <returns>URL del endpoint /v1 o null si está vacía.</returns>
    public static string? NormalizeFlareSolverrUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var normalized = url.Trim().TrimEnd('/');
        if (!normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "http://" + normalized;
        }

        if (!normalized.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            normalized += "/v1";
        }

        return normalized;
    }

    private PluginConfiguration CurrentConfiguration() => _configurationProvider() ?? new PluginConfiguration();

    private async Task<string> FetchHtmlAsync(string url, PluginConfiguration config, CancellationToken cancellationToken)
    {
        if (config.FlareSolverrMode == FlareSolverrMode.Always)
        {
            _rateLimiter.EnsureCircuitClosed();
            var flareOnly = await FetchViaFlareSolverrAsync(url, config, cancellationToken).ConfigureAwait(false);
            if (flareOnly is not null)
            {
                return flareOnly;
            }

            // En modo Always los fallos de FlareSolverr cuentan como bloqueo para que el
            // circuit breaker abra tras varios intentos fallidos consecutivos.
            var flareCooldown = _rateLimiter.ReportBlock();
            if (flareCooldown.HasValue)
            {
                _logger.LogWarning(
                    "Circuit breaker de FilmAffinity abierto durante {Minutes} min para evitar empeorar el bloqueo",
                    (int)Math.Ceiling(flareCooldown.Value.TotalMinutes));
            }

            throw new FilmAffinityBlockedException(
                "FlareSolverrMode=Always y FlareSolverr no está configurado o no ha devuelto una respuesta válida.")
            {
                RetryAfter = flareCooldown
            };
        }

        _rateLimiter.EnsureCircuitClosed();

        string? html = null;
        Exception? directError = null;
        var wasBlocked = false;
        var isExplicitBlock = false;
        TimeSpan? retryAfter = null;

        try
        {
            await _rateLimiter.WaitForTurnAsync(cancellationToken).ConfigureAwait(false);
            using var request = CreateFilmAffinityRequest(url, config);

            // Cuenta como petición de red solo lo que sale realmente a la red (los aciertos
            // de caché ya han retornado antes).
            Interlocked.Increment(ref _networkRequestCount);

            using var response = await _httpClientFactory.CreateClient(HttpClientName)
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (FilmAffinityBlockDetector.IsBlocked(response.StatusCode, body))
            {
                wasBlocked = true;
                isExplicitBlock = true;
                retryAfter = TryGetRetryAfter(response, _rateLimiter.TimeProvider.GetUtcNow());
                directError = new FilmAffinityBlockedException(
                    $"FilmAffinity ha bloqueado la petición (HTTP {(int)response.StatusCode}) para {url}")
                {
                    RetryAfter = retryAfter
                };
                _logger.LogWarning("FilmAffinity bloqueó la petición a {Url} con HTTP {Status}", url, (int)response.StatusCode);
            }
            else if (!response.IsSuccessStatusCode)
            {
                directError = new HttpRequestException(
                    $"FilmAffinity respondió HTTP {(int)response.StatusCode} a {url}", null, response.StatusCode);
                _logger.LogWarning("FilmAffinity respondió HTTP {Status} a {Url}", (int)response.StatusCode, url);
            }
            else
            {
                html = body;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            wasBlocked = true;
            directError = new FilmAffinityBlockedException($"Timeout al contactar con FilmAffinity: {url}");
            _logger.LogWarning("Timeout al contactar con FilmAffinity: {Url}", url);
        }
        catch (HttpRequestException ex)
        {
            directError = ex;
            _logger.LogWarning(ex, "Error de red al contactar con FilmAffinity: {Url}", url);
        }

        if (html is not null)
        {
            _rateLimiter.ReportSuccess();
            return html;
        }

        // Solo merece la pena el rodeo de FlareSolverr cuando FilmAffinity nos bloquea:
        // un 404 u otro error HTTP no bloqueante no debe provocar una llamada lenta.
        if (config.FlareSolverrMode == FlareSolverrMode.Fallback
            && wasBlocked
            && !string.IsNullOrWhiteSpace(config.FlareSolverrUrl))
        {
            var flareHtml = await FetchViaFlareSolverrAsync(url, config, cancellationToken).ConfigureAwait(false);
            if (flareHtml is not null)
            {
                return flareHtml;
            }
        }

        if (wasBlocked)
        {
            var openedFor = _rateLimiter.ReportBlock(retryAfter, openImmediately: isExplicitBlock);
            if (openedFor.HasValue)
            {
                _logger.LogWarning(
                    "Circuit breaker de FilmAffinity abierto durante {Minutes} min para evitar empeorar el bloqueo",
                    (int)Math.Ceiling(openedFor.Value.TotalMinutes));
            }

            throw new FilmAffinityBlockedException(
                directError?.Message ?? "FilmAffinity ha bloqueado la petición.",
                directError is FilmAffinityBlockedException ? directError.InnerException : directError)
            {
                RetryAfter = openedFor ?? retryAfter
            };
        }

        throw new HttpRequestException(
            $"No se pudo obtener {url} de FilmAffinity.", directError);
    }

    internal static TimeSpan? TryGetRetryAfter(HttpResponseMessage response, DateTimeOffset now)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        TimeSpan? delta = null;
        if (retryAfter.Delta.HasValue)
        {
            delta = retryAfter.Delta.Value;
        }
        else if (retryAfter.Date.HasValue)
        {
            delta = retryAfter.Date.Value - now;
        }

        if (!delta.HasValue || delta.Value <= TimeSpan.Zero)
        {
            return null;
        }

        return delta.Value > FilmAffinityRateLimiter.MaxCircuitBreakerCooldown
            ? FilmAffinityRateLimiter.MaxCircuitBreakerCooldown
            : delta.Value;
    }

    private async Task<string?> FetchViaFlareSolverrAsync(string url, PluginConfiguration config, CancellationToken cancellationToken)
    {
        var endpoint = NormalizeFlareSolverrUrl(config.FlareSolverrUrl);
        if (endpoint is null)
        {
            _logger.LogWarning("FlareSolverr está activado pero no hay URL configurada");
            return null;
        }

        await _rateLimiter.WaitForTurnAsync(cancellationToken).ConfigureAwait(false);

        var timeoutMs = Math.Max(5000, config.FlareSolverrTimeoutMs);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linkedCts.CancelAfter(TimeSpan.FromMilliseconds(timeoutMs + 15000));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(new
                {
                    cmd = "request.get",
                    url,
                    maxTimeout = timeoutMs
                })
            };

            Interlocked.Increment(ref _networkRequestCount);

            using var response = await _httpClientFactory.CreateClient(FlareSolverrClientName)
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, linkedCts.Token)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(linkedCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FlareSolverr respondió HTTP {Status} para {Url}", (int)response.StatusCode, url);
                return null;
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (!root.TryGetProperty("status", out var status)
                || !string.Equals(status.GetString(), "ok", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("FlareSolverr no devolvió status=ok para {Url}", url);
                return null;
            }

            if (!root.TryGetProperty("solution", out var solution))
            {
                _logger.LogWarning("FlareSolverr no devolvió solución para {Url}", url);
                return null;
            }

            if (solution.TryGetProperty("status", out var solutionStatus)
                && solutionStatus.ValueKind == JsonValueKind.Number
                && FilmAffinityBlockDetector.IsBlockingStatusCode((HttpStatusCode)solutionStatus.GetInt32()))
            {
                _logger.LogWarning("FlareSolverr devolvió HTTP bloqueado {Status} para {Url}", solutionStatus.GetInt32(), url);
                return null;
            }

            if (!solution.TryGetProperty("response", out var responseElement)
                || responseElement.ValueKind != JsonValueKind.String)
            {
                _logger.LogWarning("FlareSolverr no devolvió solution.response para {Url}", url);
                return null;
            }

            var html = responseElement.GetString();
            if (string.IsNullOrWhiteSpace(html) || FilmAffinityBlockDetector.IsChallengeHtml(html))
            {
                _logger.LogWarning("FlareSolverr devolvió contenido vacío o un reto anti-bot para {Url}", url);
                return null;
            }

            _rateLimiter.ReportSuccess();
            return html;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Timeout al contactar con FlareSolverr para {Url}", url);
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Respuesta JSON inválida de FlareSolverr para {Url}", url);
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Error de red al contactar con FlareSolverr para {Url}", url);
            return null;
        }
    }

    private static HttpRequestMessage CreateFilmAffinityRequest(string url, PluginConfiguration config)
    {
        // HTTP/1.1 explícito: Cloudflare devuelve 403 a HTTP/2 desde servidores Linux
        // y 200 a HTTP/1.1. Se fija también en la petición para no depender solo del
        // DefaultRequestVersion del HttpClient con nombre.
        var request = new HttpRequestMessage(HttpMethod.Get, url)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower
        };
        request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        request.Headers.TryAddWithoutValidation("Accept", BrowserAccept);
        request.Headers.TryAddWithoutValidation("Accept-Language", BuildAcceptLanguage(config.Locale));
        request.Headers.TryAddWithoutValidation("Referer", $"{BaseUrl}/");
        request.Headers.TryAddWithoutValidation("Upgrade-Insecure-Requests", "1");
        request.Headers.TryAddWithoutValidation("Cache-Control", "no-cache");
        return request;
    }
}
