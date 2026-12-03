[English](README.md) | **Español**

# Jellyfin.Plugin.FilmAffinity

Plugin de metadatos de **[FilmAffinity](https://www.filmaffinity.com/)** para **Jellyfin 12.4 o superior** (.NET 10).

- **GUID del plugin:** `b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40`
- **Versión:** `2.0.2.0`
- **Target ABI:** `12.4.0.0`
- **Categoría:** Metadata

## Qué hace el plugin

El plugin solo extrae dos campos de FilmAffinity:

1. **`CommunityRating`** — nota media de FilmAffinity (0–10).
2. **`ProviderIds["FilmAffinity"]`** — identificador de FilmAffinity, que además genera el **enlace externo** (con el locale configurado) y el **ID externo** en la ficha del elemento.

Tipos soportados:

- **Películas** (`Movie`).
- **Series a nivel de serie** (`Series`). Temporadas y episodios no se tocan.

Cómo obtiene la nota:

- **Elementos sin ID de FilmAffinity:** la nota y el número de votos se leen directamente de la tarjeta de búsqueda de FilmAffinity (**1 petición HTTP por elemento**).
- **Elementos con ID de FilmAffinity existente:** el plugin pide directamente su ficha.

### Lo que el plugin NO hace

Nunca sobrescribe `Name`, `Overview`, `ProductionYear`, géneros, reparto, estudios, pósters ni fondos. Esos datos siguen viniendo de **TheMovieDb** (TMDb) o de tu proveedor principal. Tampoco descarga imágenes: solo expone las URLs de miniatura de FilmAffinity en el diálogo manual de identificación.

## Requisitos y compatibilidad

- **Jellyfin 12.4 o superior** (compilado contra paquetes `12.4.0`, `targetAbi` `12.4.0.0`, `.NET 10`).

> [!IMPORTANT]
> La versión `1.0.0.0` era para Jellyfin 10.10 y sigue en `manifest.json`. En **Jellyfin 12.x** debes instalar la **2.x**: la `1.0.0.0` se instala sin error pero falla en tiempo de ejecución.

Al actualizar desde la `1.0.0.0`:

- **Caché en disco:** lleva versión de esquema; al actualizar desde la `1.0.0.0` se descarta y se reconstruye sola.
- **Opción renombrada:** `ScheduledTaskMaxItemsPerRun` pasa a llamarse `ScheduledTaskMaxRequestsPerRun`.

## Instalación

### Opción A: repositorio de plugins (recomendada)

1. En Jellyfin abre **Panel de control → Plugins → Repositorios**.
2. Añade la URL del manifiesto del repositorio:
   `https://raw.githubusercontent.com/SkynetKai/jellyfin-plugin-filmaffinity/main/manifest.json`
3. Ve a **Plugins → Catálogo**, busca **FilmAffinity** e instala la versión **2.x**.
4. Reinicia Jellyfin.

### Opción B: instalación manual

1. Descarga el ZIP de una release `2.x` (`Jellyfin.Plugin.FilmAffinity_<versión>.zip`) desde [Releases](https://github.com/SkynetKai/jellyfin-plugin-filmaffinity/releases).
2. Crea la carpeta `plugins/FilmAffinity` dentro del directorio de configuración de Jellyfin:
   - Linux (paquete Debian/Ubuntu): `/var/lib/jellyfin/plugins/FilmAffinity/`
   - Windows: `%LOCALAPPDATA%\jellyfin\plugins\FilmAffinity\` o `C:\ProgramData\Jellyfin\Server\plugins\FilmAffinity\`
   - Docker: `/config/plugins/FilmAffinity/`
3. Copia dentro `Jellyfin.Plugin.FilmAffinity.dll` y `HtmlAgilityPack.dll`.
4. Reinicia Jellyfin.

## Configuración recomendada en Jellyfin

Para que la nota de FilmAffinity prevalezca y **TheMovieDb** (TMDb) siga aportando sinopsis, reparto e imágenes:

1. Abre **Panel de control → Bibliotecas** y edita cada biblioteca de **Películas** y **Series** (**Administrar biblioteca → Editar**).
2. Baja hasta **Descargadores de metadatos**.
3. Activa **FilmAffinity** y **TheMovieDb**.
4. Coloca **FilmAffinity** **por encima** de **TheMovieDb**.
5. Guarda y refresca los metadatos de la biblioteca (o de los elementos que quieras).

Al ejecutarse primero (con `Order = 0`), FilmAffinity fija `CommunityRating` y `ProviderIds["FilmAffinity"]`, y TheMovieDb rellena el resto de metadatos sin sobrescribir la nota.

## Configuración del plugin

La configuración está en **Panel de control → Plugins → FilmAffinity**.

| Campo | Por defecto | Descripción |
| --- | --- | --- |
| `Locale` | `es` | Locale de FilmAffinity (`es`, `en`, `ar`, `mx`, `cl`, `co`, `uy`, `pe`, `ec`, `ve`). Afecta a las URLs y a `Accept-Language`. |
| `RequestDelayMs` | `5000` | Retardo mínimo entre peticiones HTTP consecutivas (`>= 250` ms). Añade un jitter aleatorio del 0–30 %. |
| `CacheTtlDays` | `30` | Días de validez de la caché en disco (`>= 0`). `0` omite las lecturas de caché sin borrar el fichero. |
| `MinimumVotes` | `0` | Votos mínimos para aplicar una nota (`>= 0`). Por debajo se conserva la nota existente. |
| `MinimumMatchScore` | `0.72` | Umbral de confianza del emparejamiento (`0.1`–`1.0`). |
| `FlareSolverrMode` | `Fallback` | `Disabled`, `Fallback` (solo si hay bloqueo) o `Always`. |
| `FlareSolverrUrl` | `""` | URL base de FlareSolverr (añade `/v1` automáticamente si falta). |
| `FlareSolverrTimeoutMs` | `60000` | Timeout de FlareSolverr en milisegundos (`>= 5000` ms). |
| `CircuitBreakerCooldownMinutes` | `120` | Enfriamiento base tras un bloqueo (`>= 1` min); se duplica de forma progresiva ante bloqueos seguidos sin éxito (hasta 24 h) y respeta cabeceras `Retry-After` mayores. |
| `MaxRequestsPerHour` | `50` | Tope global de peticiones de red en ventana móvil de 1 hora entre refrescos de metadatos y la tarea programada (`0` = sin límite). La caché no cuenta. |
| `EnableScheduledTask` | `true` | Activa la tarea programada de refresco de puntuaciones. |
| `ScheduledTaskMaxRequestsPerRun` | `50` | Máximo de peticiones HTTP a FilmAffinity por ejecución de la tarea (`0` = sin límite). Renombrada desde `ScheduledTaskMaxItemsPerRun`. Los elementos servidos desde caché no cuentan. |

## Transporte y FlareSolverr (opcional)

El plugin fuerza **HTTP/1.1** (`HttpVersion.Version11`) a propósito. Verificado el 2026-12-02 desde un servidor Linux: .NET con HTTP/1.1 recibe `200`, mientras que con HTTP/2 recibe `403` de Cloudflare.

En redes donde FilmAffinity bloquee igualmente las peticiones directas (`403`, `429`, `503` o reto de Cloudflare), puedes usar [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr) de forma opcional:

```bash
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped flaresolverr/flaresolverr:latest
```

En la configuración del plugin:

- **`Disabled`:** solo peticiones directas.
- **`Fallback` (recomendado):** intenta primero la petición directa y usa FlareSolverr únicamente si hay bloqueo (errores no bloqueantes como `404` no llaman a FlareSolverr).
- **`Always`:** envía todas las peticiones a través de FlareSolverr.
- **URL:** `http://localhost:8191` (`/v1` se añade automáticamente).

Un bloqueo explícito HTTP/Cloudflare (`403`, `429`, `503` o reto HTML) abre el circuit breaker al instante durante `CircuitBreakerCooldownMinutes` (o una cabecera `Retry-After` mayor) y duplica el enfriamiento de forma progresiva ante bloqueos consecutivos sin una respuesta válida intermedia (hasta 24 h). Los timeouts transitorios y fallos de FlareSolverr mantienen un umbral de 3 fallos consecutivos. Además, `MaxRequestsPerHour` limita el total de peticiones salientes en una ventana móvil de 1 hora tanto en refrescos de metadatos de Jellyfin como en la tarea programada.

## Tarea programada

En **Panel de control → Tareas programadas → Actualizar puntuaciones de FilmAffinity** puedes lanzarla a mano o cambiar su programación (por defecto, cada 24 horas).

Comportamiento:

- Recorre películas (`Movie`) y series (`Series`) no virtuales.
- **Procesa primero los elementos sin ID de FilmAffinity**, para que el cupo de peticiones priorice los elementos aún sin enlazar.
- **Aplica `ScheduledTaskMaxRequestsPerRun`:** cuenta peticiones reales de red a FilmAffinity (`0` = sin límite); los elementos servidos desde caché no cuentan y el resto queda para la siguiente ejecución.
- Con ID existente pide la ficha (si un ID explícito no devuelve ficha, se conserva y no se busca por título); sin ID busca primero por título original (se omite si no está en alfabeto latino, p. ej. coreano o japonés, porque FilmAffinity no lo indexa), hace fallback al localizado y toma la nota directamente de la tarjeta de búsqueda (1 petición por elemento emparejado).
- Nunca borra ni sobrescribe una nota existente si FilmAffinity muestra `"--"` o no alcanza `MinimumVotes`.
- Omite errores de red puntuales (`HttpRequestException`) y se detiene limpiamente ante un bloqueo (`FilmAffinityBlockedException`).

## Cómo funciona por dentro

- **Parser HTML** (`Parsing/FilmAffinityHtmlParser.cs`): parsea tarjetas de búsqueda (`div.movie-card[data-movie-id]` con `.mc-title`, `.mc-year`, `.avg`, `.count`, `span.type` y pósters con lazyload en `data-srcset`), fichas (`#main-title`, `#movie-rat-avg`, `#movie-count-rat`, `dl.movie-info`, `itemprop`, JSON-LD) y redirecciones a coincidencia única sin falsos positivos en búsquedas vacías.
- **Emparejamiento** (`Matching/FilmAffinityMatcher.cs`): compara título localizado, título original (derivado del nombre del póster de FilmAffinity en las tarjetas de búsqueda) y año `±1`; normaliza diacríticos/puntuación, quita sufijos de tipo y combina similitud Levenshtein + Jaccard; descarta cortos, episodios sueltos (`Episodio`/`Episode`), otros formatos no largometraje (videoclips/videojuegos) y elementos del tipo contrario (serie/película).
- **Caché en disco** (`Caching/FilmAffinityCache.cs`): persistencia JSON thread-safe en `{DataFolder}/cache.json` (mediante `IApplicationPaths`), escritura atómica, reutilización de tarjetas de búsqueda vigentes al consultar una ficha por ID, TTL corto para búsquedas vacías (máx. 24 h) y versión de esquema (al actualizar desde la `1.0.0.0` se descarta y reconstruye sola).
- **Limitador y cliente** (`Client/FilmAffinityRateLimiter.cs`, `Client/FilmAffinityClient.cs`): retardo serializado con `SemaphoreSlim` y jitter del 0–30 %, presupuesto global horario en ventana móvil (`MaxRequestsPerHour`), circuit breaker thread-safe con apertura inmediata ante bloqueos explícitos, soporte de `Retry-After` y backoff progresivo hasta 24 h, transporte HTTP/1.1 forzado, cabeceras de navegador, detección de bloqueos de Cloudflare y enrutado opcional a FlareSolverr.

## Desarrollo y tests

Requisitos: **.NET SDK 10.0** (y runtime de ASP.NET Core 10).

```bash
dotnet restore
dotnet build -c Release
dotnet test --filter "Category!=Live"
```

- **Tests offline (`--filter "Category!=Live"`):** se ejecutan sin red usando HTML real recortado de FilmAffinity en `Jellyfin.Plugin.FilmAffinity.Tests/Fixtures/real/` (capturado el 2026-12-02), fixtures sintéticos y `HttpMessageHandler` simulados.
- **Tests Live (`--filter "Category=Live"`):** `LiveFilmAffinityTests.cs` hace peticiones reales a FilmAffinity. Solo son fiables desde **Linux**, porque en **Windows** Cloudflare bloquea la huella TLS de .NET (`403`) aunque `curl` funcione.

Verificación del empaquetado: la salida del plugin debe contener únicamente `Jellyfin.Plugin.FilmAffinity.dll` y `HtmlAgilityPack.dll`, sin `MediaBrowser.*.dll` ni ningún otro `Jellyfin.*.dll` (`ExcludeAssets="runtime"`).

## Estructura del repositorio

```text
Jellyfin.Plugin.FilmAffinity.sln
build.yaml                     # metadatos para jprm
manifest.json                  # repositorio de plugins de Jellyfin
Jellyfin.Plugin.FilmAffinity/
  Plugin.cs
  PluginServiceRegistrator.cs
  Configuration/               # PluginConfiguration + configPage.html
  Client/                      # cliente HTTP/1.1, FlareSolverr, limitador, detector de bloqueos
  Caching/                     # caché JSON en disco con versión de esquema
  Parsing/                     # parser HTML
  Matching/                    # motor de coincidencias y orden de títulos
  Models/                      # DTOs
  Providers/                   # IRemoteMetadataProvider (Movie/Series), IExternalId, IExternalUrlProvider
  Tasks/                       # tarea programada de refresco
Jellyfin.Plugin.FilmAffinity.Tests/
  Fixtures/real/               # capturas reales recortadas de FilmAffinity (2026-12-02)
  LiveFilmAffinityTests.cs     # tests en vivo (Category=Live, solo Linux)
.github/workflows/ci.yml
.github/workflows/release.yml
```

## Avisos

- Este plugin hace scraping de FilmAffinity y no está afiliado a FilmAffinity ni a Jellyfin.
- FilmAffinity puede cambiar su HTML o bloquear peticiones automáticas en cualquier momento; la caché, el limitador, el circuit breaker y FlareSolverr ayudan a mitigarlo.
- Úsalo de forma responsable y respeta los términos de servicio del sitio.

## Licencia

Publicado bajo licencia [MIT](LICENSE).
