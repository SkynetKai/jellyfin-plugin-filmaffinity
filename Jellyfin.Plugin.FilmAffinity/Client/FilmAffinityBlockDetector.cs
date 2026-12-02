using System.Net;

namespace Jellyfin.Plugin.FilmAffinity.Client;

/// <summary>
/// Detector de bloqueos anti-bot / retos de Cloudflare en FilmAffinity.
/// </summary>
public static class FilmAffinityBlockDetector
{
    /// <summary>
    /// Códigos HTTP que FilmAffinity usa cuando bloquea o limita peticiones.
    /// </summary>
    public static readonly HttpStatusCode[] BlockingStatusCodes =
    [
        HttpStatusCode.Forbidden,
        HttpStatusCode.TooManyRequests,
        HttpStatusCode.ServiceUnavailable
    ];

    /// <summary>
    /// Marcadores de HTML que delatan un reto de Cloudflare o una página de bloqueo.
    /// </summary>
    public static readonly string[] ChallengeMarkers =
    [
        "cf-browser-verification",
        "cf_chl_opt",
        "Just a moment...",
        "Attention Required! | Cloudflare",
        "challenges.cloudflare.com",
        "cf-turnstile",
        "challenges.cloudflare.com/turnstile"
    ];

    /// <summary>
    /// Indica si una respuesta HTTP debe considerarse un bloqueo.
    /// </summary>
    /// <param name="statusCode">Código de estado HTTP.</param>
    /// <param name="body">Cuerpo de la respuesta (opcional).</param>
    /// <returns>True si la respuesta es un bloqueo o un reto anti-bot.</returns>
    public static bool IsBlocked(HttpStatusCode statusCode, string? body)
    {
        if (Array.IndexOf(BlockingStatusCodes, statusCode) >= 0)
        {
            return true;
        }

        return IsChallengeHtml(body);
    }

    /// <summary>
    /// Indica si el HTML contiene un reto anti-bot de Cloudflare.
    /// </summary>
    /// <param name="html">HTML a analizar.</param>
    /// <returns>True si contiene un marcador de reto.</returns>
    public static bool IsChallengeHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return false;
        }

        foreach (var marker in ChallengeMarkers)
        {
            if (html.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Indica si un código de estado HTTP es de bloqueo directo (403/429/503).
    /// </summary>
    /// <param name="statusCode">Código de estado.</param>
    /// <returns>True si el código está en la lista de bloqueos.</returns>
    public static bool IsBlockingStatusCode(HttpStatusCode statusCode)
        => Array.IndexOf(BlockingStatusCodes, statusCode) >= 0;
}
