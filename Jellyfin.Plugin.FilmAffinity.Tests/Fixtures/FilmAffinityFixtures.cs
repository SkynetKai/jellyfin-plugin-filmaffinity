namespace Jellyfin.Plugin.FilmAffinity.Tests.Fixtures;

/// <summary>
/// Fragmentos HTML de FilmAffinity usados en los tests (sin acceso a red).
/// </summary>
public static class FilmAffinityFixtures
{
    /// <summary>
    /// Ficha de película en español: nota con coma, votos con punto.
    /// </summary>
    public const string SpanishFilmPage = """
        <!DOCTYPE html>
        <html lang="es">
        <head>
            <link rel="canonical" href="https://www.filmaffinity.com/es/film123456.html" />
            <meta property="og:url" content="https://www.filmaffinity.com/es/film123456.html" />
            <meta property="og:title" content="El padrino" />
            <meta property="og:image" content="https://pics.filmaffinity.com/padrino.jpg" />
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@type": "Movie",
              "name": "El padrino",
              "datePublished": "1972",
              "aggregateRating": {
                "@type": "AggregateRating",
                "ratingValue": "8,4",
                "ratingCount": "145.620"
              }
            }
            </script>
        </head>
        <body>
            <div id="movie-main-image-container">
                <img data-src="//pics.filmaffinity.com/padrino.jpg" src="/imgs/blank.gif" />
            </div>
            <h1 id="main-title"><span class="title">El padrino</span></h1>
            <div id="movie-rat-avg" itemprop="ratingValue">8,4</div>
            <div id="movie-count-rat" itemprop="ratingCount">145.620 votos</div>
            <dl class="movie-info">
                <dt>Título original</dt>
                <dd>The Godfather <span class="aka">(aka)</span></dd>
                <dt>Año</dt>
                <dd>1972</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha en inglés: nota con punto, votos con coma, itemprop y datePublished.
    /// </summary>
    public const string EnglishFilmPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <link rel="canonical" href="https://www.filmaffinity.com/en/film654321.html" />
        </head>
        <body>
            <div class="movie-poster"><img src="https://pics.filmaffinity.com/godfather_en.jpg" /></div>
            <h1 id="main-title">The Godfather</h1>
            <span itemprop="ratingValue" content="8.4">8.4</span>
            <span itemprop="ratingCount" content="145,620">145,620 votes</span>
            <span itemprop="datePublished" content="1972-03-24">1972</span>
            <dl class="movie-info">
                <dt>Original title</dt>
                <dd>The Godfather</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha sin nota ("--") y con cero votos.
    /// </summary>
    public const string FilmPageWithoutRating = """
        <html>
        <head><link rel="canonical" href="https://www.filmaffinity.com/es/film777777.html" /></head>
        <body>
            <h1 id="main-title">Película sin nota</h1>
            <div id="movie-rat-avg">--</div>
            <div id="movie-count-rat">0 votos</div>
            <dl class="movie-info">
                <dt>Año</dt>
                <dd>2024</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha con nota fuera de rango.
    /// </summary>
    public const string FilmPageWithInvalidRating = """
        <html>
        <head><link rel="canonical" href="https://www.filmaffinity.com/es/film888888.html" /></head>
        <body>
            <h1 id="main-title">Nota imposible</h1>
            <div id="movie-rat-avg">11,2</div>
            <div id="movie-count-rat">1.000</div>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha de serie de TV (marcador en el título).
    /// </summary>
    public const string SeriesPage = """
        <html>
        <head><link rel="canonical" href="https://www.filmaffinity.com/es/film111222.html" /></head>
        <body>
            <h1 id="main-title">Breaking Bad (Serie de TV)</h1>
            <div id="movie-rat-avg">9,0</div>
            <div id="movie-count-rat">123.456</div>
            <dl class="movie-info">
                <dt>Título original</dt>
                <dd>Breaking Bad</dd>
                <dt>Año</dt>
                <dd>2008</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha de miniserie de TV.
    /// </summary>
    public const string MiniSeriesPage = """
        <html>
        <head><link rel="canonical" href="https://www.filmaffinity.com/es/film333444.html" /></head>
        <body>
            <h1 id="main-title">Chernobyl (Miniserie de TV)</h1>
            <div id="movie-rat-avg">9,3</div>
            <div id="movie-count-rat">50.000</div>
            <dl class="movie-info">
                <dt>Año</dt>
                <dd>2019</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha que solo expone datos por JSON-LD.
    /// </summary>
    public const string JsonLdSeriesPage = """
        <html>
        <head>
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@type": "TVSeries",
              "name": "Chernobyl",
              "datePublished": "2019-05-06",
              "aggregateRating": {
                "@type": "AggregateRating",
                "ratingValue": 9.3,
                "ratingCount": 50000
              }
            }
            </script>
        </head>
        <body></body>
        </html>
        """;

    /// <summary>
    /// Resultados de búsqueda con layout clásico (se-it) y un cortometraje.
    /// </summary>
    public const string SearchResultsPage = """
        <html>
        <body>
            <div class="se-it">
                <div class="mc-poster"><img data-src="//pics.filmaffinity.com/padrino.jpg" /></div>
                <div class="mc-info-container">
                    <div class="mc-title"><a href="/es/film111111.html">El padrino</a></div>
                    <div class="mc-year">1972</div>
                </div>
            </div>
            <div class="se-it">
                <div class="mc-info-container">
                    <div class="mc-title"><a href="/es/film222222.html">Un corto (C)</a></div>
                    <div class="mc-year">2015</div>
                </div>
            </div>
            <div class="se-it">
                <div class="mc-info-container">
                    <div class="mc-title"><a href="/es/film333333.html">Breaking Bad (Serie de TV)</a></div>
                    <div class="mc-year">2008</div>
                </div>
            </div>
        </body>
        </html>
        """;

    /// <summary>
    /// Resultados con el layout nuevo basado en movie-card.
    /// </summary>
    public const string MovieCardSearchResultsPage = """
        <html>
        <body>
            <div class="movie-card">
                <a href="/es/film444444.html">Dune (2021)</a>
                <img src="https://pics.filmaffinity.com/dune.jpg" />
            </div>
            <div class="movie-card">
                <a href="/es/film555555.html">Dune: Parte dos (2024)</a>
                <img src="https://pics.filmaffinity.com/dune2.jpg" />
            </div>
        </body>
        </html>
        """;

    /// <summary>
    /// Página de reto de Cloudflare.
    /// </summary>
    public const string CloudflareChallengePage = """
        <!DOCTYPE html>
        <html>
        <head><title>Just a moment...</title></head>
        <body>
            <div id="cf_chl_opt"></div>
            <script src="https://challenges.cloudflare.com/turnstile/v0/api.js"></script>
        </body>
        </html>
        """;
}
