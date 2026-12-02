using System.Net;
using System.Net.Http.Headers;

namespace Jellyfin.Plugin.FilmAffinity.Tests.Fakes;

/// <summary>
/// Handler HTTP que registra peticiones y responde con una función.
/// </summary>
public sealed class RecordingHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    /// <summary>
    /// Inicializa el handler.
    /// </summary>
    public RecordingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    /// <summary>
    /// Peticiones recibidas.
    /// </summary>
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>
    /// Cuerpos de las peticiones recibidas (null si no tenían cuerpo).
    /// </summary>
    public List<string?> RequestBodies { get; } = [];

    /// <summary>
    /// Número de llamadas realizadas al handler.
    /// </summary>
    public int CallCount => Requests.Count;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (request.Content is null)
        {
            RequestBodies.Add(null);
        }
        else
        {
            RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
        }

        return _responder(request);
    }

    /// <summary>
    /// Crea una respuesta HTML.
    /// </summary>
    public static HttpResponseMessage Html(string html, HttpStatusCode statusCode = HttpStatusCode.OK)
        => new(statusCode)
        {
            Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html")
        };

    /// <summary>
    /// Crea una respuesta JSON.
    /// </summary>
    public static HttpResponseMessage Json(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
        => new(statusCode)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };
}

/// <summary>
/// IHttpClientFactory de prueba que asigna un handler a cada nombre de cliente.
/// </summary>
public sealed class StubHttpClientFactory : IHttpClientFactory
{
    private readonly Dictionary<string, HttpMessageHandler> _handlers = new(StringComparer.Ordinal);
    private readonly HttpMessageHandler _fallback = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException("Cliente HTTP no configurado en el test"));

    /// <summary>
    /// Asigna un handler a un nombre de cliente.
    /// </summary>
    public StubHttpClientFactory Map(string name, HttpMessageHandler handler)
    {
        _handlers[name] = handler;
        return this;
    }

    /// <inheritdoc />
    public HttpClient CreateClient(string name)
        => new(_handlers.TryGetValue(name, out var handler) ? handler : _fallback, disposeHandler: false);
}

/// <summary>
/// Helpers de cabeceras.
/// </summary>
public static class HttpHeaderExtensions
{
    /// <summary>
    /// Devuelve el primer valor de una cabecera o null.
    /// </summary>
    public static string? FirstValue(this HttpRequestMessage request, string name)
        => request.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    /// <summary>
    /// Devuelve el valor de Accept-Language.
    /// </summary>
    public static string? AcceptLanguage(this HttpRequestMessage request)
        => request.Headers.AcceptLanguage.FirstOrDefault()?.ToString();
}
