namespace Jellyfin.Plugin.FilmAffinity.Tests.Fixtures;

/// <summary>
/// Fragmentos HTML de FilmAffinity usados en los tests (sin acceso a red).
/// Reproducen la estructura real de FilmAffinity (capturas de 2026-12-02):
/// fichas con <c>#main-title</c> + <c>span.movie-type</c>, <c>#movie-rat-avg</c>,
/// <c>#movie-count-rat</c> y <c>dl.movie-info</c>; tarjetas <c>div.movie-card</c>
/// con <c>mc-title</c>, <c>mc-year</c>, <c>span.type</c>, <c>avg</c>, <c>count</c>
/// y póster lazyload con <c>data-srcset</c>.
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
            <meta property="og:title" content="El padrino  (1972)" />
            <meta property="og:image" content="https://pics.filmaffinity.com/padrino.jpg" />
        </head>
        <body>
            <h1 id="main-title">
                <span itemprop="name">El padrino</span>
                <span class="movie-type"></span>
            </h1>
            <div id="movie-main-image-container">
                <a class="lightbox" href="https://pics.filmaffinity.com/padrino-large.jpg" title="El padrino " data-movie-id="123456">
                    <img itemprop="image" src="https://pics.filmaffinity.com/padrino.jpg" srcset="/images/empty.gif" alt="El padrino " />
                </a>
            </div>
            <div id="rat-avg-container">
                <div id="movie-rat-avg" itemprop="ratingValue" content="8,4">8,4</div>
                <div id="movie-count-rat"><span itemprop="ratingCount" content="145620">145.620</span></div>
            </div>
            <dl class="movie-info">
                <dt>Título original</dt>
                <dd>The Godfather</dd>
                <dt>Año</dt>
                <dd itemprop="datePublished">1972</dd>
                <dt>Género</dt>
                <dd class="card-genres">
                    <span itemprop="genre"><a href="https://www.filmaffinity.com/es/moviegenre.php?genre=DR&amp;attr=rat_count&amp;nodoc">Drama</a></span>
                </dd>
            </dl>
            <div class="jw-movie-card-templates">
                <div class="modal fade" id="jw-movie-card-providers-modal"><div class="movie-title"></div></div>
            </div>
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
            <meta property="og:title" content="The Godfather  (1972)" />
        </head>
        <body>
            <h1 id="main-title">
                <span itemprop="name">The Godfather</span>
                <span class="movie-type"></span>
            </h1>
            <div id="movie-main-image-container">
                <a class="lightbox" title="The Godfather " data-movie-id="654321">
                    <img itemprop="image" src="https://pics.filmaffinity.com/godfather_en-mmed.jpg" alt="The Godfather " />
                </a>
            </div>
            <div id="rat-avg-container">
                <div id="movie-rat-avg" itemprop="ratingValue" content="8.4">8.4</div>
                <div id="movie-count-rat"><span itemprop="ratingCount" content="145,620">145,620 votes</span></div>
            </div>
            <dl class="movie-info">
                <dt>Original title</dt>
                <dd>The Godfather</dd>
                <dt>Year</dt>
                <dd itemprop="datePublished">1972</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha sin nota: FilmAffinity no sirve el bloque de puntuación cuando no hay votos.
    /// </summary>
    public const string FilmPageWithoutRating = """
        <html>
        <head><link rel="canonical" href="https://www.filmaffinity.com/es/film777777.html" /></head>
        <body>
            <h1 id="main-title">
                <span itemprop="name">Película sin nota</span>
                <span class="movie-type"></span>
            </h1>
            <div id="movie-main-image-container">
                <a class="lightbox" title="Película sin nota " data-movie-id="777777">
                    <img itemprop="image" src="https://pics.filmaffinity.com/sin_nota-mmed.jpg" alt="Película sin nota " />
                </a>
            </div>
            <dl class="movie-info">
                <dt>Año</dt>
                <dd itemprop="datePublished">2024</dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha de serie de TV: badge de tipo, género TV_SE y póster "(Serie de TV)".
    /// </summary>
    public const string SeriesPage = """
        <html>
        <head>
            <link rel="canonical" href="https://www.filmaffinity.com/es/film111222.html" />
            <meta property="og:title" content="Breaking Bad (Serie de TV) (2008)" />
        </head>
        <body>
            <h1 id="main-title">
                <span itemprop="name">Breaking Bad</span>
                <span class="movie-type"><span class="type">Serie</span></span>
            </h1>
            <div id="movie-main-image-container">
                <a class="lightbox" title="Breaking Bad (Serie de TV)" data-movie-id="111222">
                    <img itemprop="image" src="https://pics.filmaffinity.com/breaking_bad-mmed.jpg" alt="Breaking Bad (Serie de TV)" />
                </a>
            </div>
            <div id="rat-avg-container">
                <div id="movie-rat-avg" itemprop="ratingValue" content="9.0">9,0</div>
                <div id="movie-count-rat"><span itemprop="ratingCount" content="123456">123.456</span></div>
            </div>
            <dl class="movie-info">
                <dt>Título original</dt>
                <dd>Breaking Bad</dd>
                <dt>Año</dt>
                <dd itemprop="datePublished">2008</dd>
                <dt>Género</dt>
                <dd class="card-genres">
                    <span itemprop="genre"><a href="https://www.filmaffinity.com/es/moviegenre.php?genre=TV_SE&amp;attr=rat_count&amp;nodoc">Serie de TV</a></span>
                </dd>
            </dl>
        </body>
        </html>
        """;

    /// <summary>
    /// Ficha de miniserie de TV: badge "Miniserie" y género TV_SE.
    /// </summary>
    public const string MiniSeriesPage = """
        <html>
        <head>
            <link rel="canonical" href="https://www.filmaffinity.com/es/film333444.html" />
            <meta property="og:title" content="Chernobyl (Miniserie de TV) (2019)" />
        </head>
        <body>
            <h1 id="main-title">
                <span itemprop="name">Chernobyl</span>
                <span class="movie-type"><span class="type">Miniserie</span></span>
            </h1>
            <div id="movie-main-image-container">
                <a class="lightbox" title="Chernobyl (Miniserie de TV)" data-movie-id="333444">
                    <img itemprop="image" src="https://pics.filmaffinity.com/chernobyl-mmed.jpg" alt="Chernobyl (Miniserie de TV)" />
                </a>
            </div>
            <div id="rat-avg-container">
                <div id="movie-rat-avg" itemprop="ratingValue" content="9.3">9,3</div>
                <div id="movie-count-rat"><span itemprop="ratingCount" content="50000">50.000</span></div>
            </div>
            <dl class="movie-info">
                <dt>Año</dt>
                <dd itemprop="datePublished">2019</dd>
                <dt>Género</dt>
                <dd class="card-genres">
                    <span itemprop="genre"><a href="https://www.filmaffinity.com/es/moviegenre.php?genre=TV_SE&amp;attr=rat_count&amp;nodoc">Serie de TV</a></span>
                </dd>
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
    /// Resultados de búsqueda con la estructura real: li.se-it + div.movie-card[data-movie-id],
    /// mc-title con dos enlaces (escritorio/móvil), span.type y póster lazyload con data-srcset.
    /// </summary>
    public const string SearchResultsPage = """
        <html>
        <body>
            <h1 id="main-title">Resultados para "el padrino"</h1>
            <ul class="fa-list-group year-group mt-3">
                <li class="se-it  ">
                    <div class="group-by year ye-w">1972</div>
                    <ul class="fa-list-group mcs-group">
                        <li>
                            <div class="item-search">
                                <div class="fa-card">
                                    <div class="row movie-card movie-card-1" data-movie-id="111111">
                                        <div class="col-3 col-md-2 poster-col">
                                            <a href="https://www.filmaffinity.com/es/film111111.html"><div class="mc-poster"><img src="/images/empty.gif" data-sizes="auto" class="lazyload" data-srcset="https://pics.filmaffinity.com/padrino-111111111-msmall.jpg 150w, https://pics.filmaffinity.com/padrino-111111111-mmed.jpg 300w" alt="El padrino " /></div></a>
                                        </div>
                                        <div class="col position-relative mc-info-container">
                                            <div class="card-body">
                                                <div class="fs-6 mc-title">
                                                    <a class="d-none d-md-inline-block" href="https://www.filmaffinity.com/es/film111111.html">El padrino</a>
                                                    <a class="d-md-none stretched-link" href="https://www.filmaffinity.com/es/film111111.html">El padrino</a>
                                                </div>
                                                <div class="mt-2"><img class="nflag" src="/imgs/countries2/US.png" alt="Estados Unidos"><span class="mc-year ms-1">1972</span></div>
                                                <div class="mt-2 d-flex ratings-wrap">
                                                    <div class="fa-avg-rat-box rat-box-sm d-flex align-items-center">
                                                        <div class="avg mx-0">9,0</div>
                                                        <div class="count text-nowrap ms-2">179.178 <i class="fa fa-simple-user-o-fa"></i></div>
                                                    </div>
                                                </div>
                                            </div>
                                        </div>
                                    </div>
                                </div>
                            </div>
                        </li>
                    </ul>
                </li>
                <li class="se-it  ">
                    <div class="group-by year ye-w">2015</div>
                    <ul class="fa-list-group mcs-group">
                        <li>
                            <div class="item-search">
                                <div class="fa-card">
                                    <div class="row movie-card movie-card-1" data-movie-id="222222">
                                        <div class="col position-relative mc-info-container">
                                            <div class="card-body">
                                                <div class="fs-6 mc-title">
                                                    <a class="d-none d-md-inline-block" href="https://www.filmaffinity.com/es/film222222.html">Un corto</a>
                                                    <a class="d-md-none stretched-link" href="https://www.filmaffinity.com/es/film222222.html">Un corto</a>
                                                </div>
                                                <div class="types-wrapper"><span class="type">Cortometraje</span><span class="type">Animación</span></div>
                                                <div class="mt-2"><span class="mc-year ms-1">2015</span></div>
                                            </div>
                                        </div>
                                    </div>
                                </div>
                            </div>
                        </li>
                    </ul>
                </li>
                <li class="se-it  ">
                    <div class="group-by year ye-w">2008</div>
                    <ul class="fa-list-group mcs-group">
                        <li>
                            <div class="item-search">
                                <div class="fa-card">
                                    <div class="row movie-card movie-card-1" data-movie-id="333333">
                                        <div class="col position-relative mc-info-container">
                                            <div class="card-body">
                                                <div class="fs-6 mc-title">
                                                    <a class="d-none d-md-inline-block" href="https://www.filmaffinity.com/es/film333333.html">Breaking Bad</a>
                                                    <a class="d-md-none stretched-link" href="https://www.filmaffinity.com/es/film333333.html">Breaking Bad</a>
                                                </div>
                                                <div class="types-wrapper"><span class="type">Serie</span></div>
                                                <div class="mt-2"><span class="mc-year ms-1">2008</span></div>
                                            </div>
                                        </div>
                                    </div>
                                </div>
                            </div>
                        </li>
                    </ul>
                </li>
            </ul>
        </body>
        </html>
        """;

    /// <summary>
    /// Resultados con el layout real de tarjetas (div.movie-card) sin el envoltorio li.se-it.
    /// </summary>
    public const string MovieCardSearchResultsPage = """
        <html>
        <body>
            <div class="fa-card">
                <div class="row movie-card movie-card-1" data-movie-id="444444">
                    <div class="col-3 col-md-2 poster-col">
                        <a href="https://www.filmaffinity.com/es/film444444.html"><div class="mc-poster"><img src="/images/empty.gif" data-srcset="https://pics.filmaffinity.com/dune-222222222-msmall.jpg 150w, https://pics.filmaffinity.com/dune-222222222-mmed.jpg 300w" alt="Dune (2021)" /></div></a>
                    </div>
                    <div class="col position-relative mc-info-container">
                        <div class="card-body">
                            <div class="fs-6 mc-title">
                                <a class="d-none d-md-inline-block" href="https://www.filmaffinity.com/es/film444444.html">Dune</a>
                                <a class="d-md-none stretched-link" href="https://www.filmaffinity.com/es/film444444.html">Dune</a>
                            </div>
                            <div class="mt-2"><span class="mc-year ms-1">2021</span></div>
                        </div>
                    </div>
                </div>
            </div>
            <div class="fa-card">
                <div class="row movie-card movie-card-1" data-movie-id="555555">
                    <div class="col position-relative mc-info-container">
                        <div class="card-body">
                            <div class="fs-6 mc-title">
                                <a class="d-none d-md-inline-block" href="https://www.filmaffinity.com/es/film555555.html">Dune: Parte dos</a>
                                <a class="d-md-none stretched-link" href="https://www.filmaffinity.com/es/film555555.html">Dune: Parte dos</a>
                            </div>
                            <div class="mt-2"><span class="mc-year ms-1">2024</span></div>
                        </div>
                    </div>
                </div>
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
