[English](README.md) | **Español**

# Jellyfin.Plugin.FilmAffinity

Plugin de metadatos de **[FilmAffinity](https://www.filmaffinity.com/)** para **Jellyfin 10.10.x** (.NET 8).

- **GUID del plugin:** `b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40`
- **Versión:** `1.0.0.0`
- **Target ABI:** `10.10.0.0`
- **Categoría:** Metadata

## Qué hace el plugin

El plugin es deliberadamente **minimalista**: solo extrae dos datos de FilmAffinity.

1. **`CommunityRating`** — la nota media de FilmAffinity (0–10).
2. **`ProviderIds["FilmAffinity"]`** — el identificador de FilmAffinity, que además genera el **enlace externo** a la ficha (usando el locale configurado) y el **ID externo** en la ficha del elemento.

Funciona con:

- **Películas** (`Movie`).
- **Series a nivel de serie** (`Series`). Los episodios y temporadas no se tocan.

### Lo que el plugin NO hace

**Nunca** sobrescribe `Name`, `Overview`, `ProductionYear`, géneros, reparto, estudios, pósters ni imágenes de fondo. Esos campos se dejan sin tocar para que los aporte **TMDb** (u otro proveedor). El plugin tampoco descarga imágenes: solo enlaza la miniatura de FilmAffinity en el diálogo de identificación.

## Instalación

### Opción A: instalación desde repositorio (recomendada)

1. En Jellyfin entra en **Panel de control → Plugins → Repositorios**.
2. Añade la URL del `manifest.json` de este repositorio:
   `https://raw.githubusercontent.com/SkynetKai/jellyfin-plugin-filmaffinity/main/manifest.json`
3. Ve a **Plugins → Catálogo**, busca **FilmAffinity** e instálalo.
4. Reinicia Jellyfin.

### Opción B: instalación manual

1. Descarga el ZIP de la última release (`Jellyfin.Plugin.FilmAffinity_<versión>.zip`) desde [Releases](https://github.com/SkynetKai/jellyfin-plugin-filmaffinity/releases).
2. Crea la carpeta `plugins/FilmAffinity` dentro del directorio de configuración de Jellyfin:
   - Linux: `/config/plugins/FilmAffinity/`
   - Windows: `%LOCALAPPDATA%\jellyfin\plugins\FilmAffinity\` o `C:\ProgramData\Jellyfin\Server\plugins\FilmAffinity\`
   - Docker: `/config/plugins/FilmAffinity/`
3. Copia dentro `Jellyfin.Plugin.FilmAffinity.dll` y `HtmlAgilityPack.dll`.
4. Reinicia Jellyfin.

## Configuración de la prioridad de metadatos (importante)

Para que la nota de FilmAffinity gane sin perder sinopsis, reparto o pósters de TMDb:

1. Abre **Panel de control → Bibliotecas**, selecciona tu biblioteca de películas o series y pulsa **Administrar biblioteca → Editar**.
2. Entra en la sección de **metadatos / descargadores de metadatos**.
3. Activa **FilmAffinity** y **TMDb**.
4. Arrastra **FilmAffinity** por **encima** de **TMDb** para que se ejecute primero.
5. Guarda y refresca los metadatos de la biblioteca (o solo de los elementos que quieras).

Así FilmAffinity escribe primero `CommunityRating` y su ID, y TMDb rellena después el resto de campos sin pisar la nota. El plugin devuelve `Order = 0` para tener prioridad sobre los proveedores con orden mayor.

## Configuración del plugin

La página de configuración está en **Panel de control → Plugins → FilmAffinity**.

| Campo | Por defecto | Descripción |
| --- | --- | --- |
| `Locale` | `es` | Locale de FilmAffinity (`es`, `en`, `ar`, `mx`, `cl`, `co`, `uy`, `pe`, `ec`, `ve`). Afecta a las URLs y a `Accept-Language`. |
| `RequestDelayMs` | `1500` | Retardo mínimo entre peticiones (>= 250 ms). Se añade un jitter aleatorio de 0–30 %. |
| `CacheTtlDays` | `7` | Días de validez de la caché en disco. `0` desactiva los aciertos de caché sin borrar el fichero existente. |
| `MinimumVotes` | `0` | Votos mínimos para aplicar una nota. Si no se alcanzan, se conserva la nota existente. |
| `MinimumMatchScore` | `0.72` | Umbral del motor de coincidencias (0,1–1,0). |
| `FlareSolverrMode` | `Fallback` | `Disabled`, `Fallback` (solo si hay bloqueo) o `Always`. |
| `FlareSolverrUrl` | `""` | URL base de FlareSolverr (se añade `/v1` si falta). |
| `FlareSolverrTimeoutMs` | `60000` | Timeout de FlareSolverr (>= 5000 ms). |
| `CircuitBreakerCooldownMinutes` | `15` | Enfriamiento tras bloqueos repetidos (>= 1 min). |
| `EnableScheduledTask` | `true` | Activa la tarea programada de refresco. |
| `ScheduledTaskMaxItemsPerRun` | `0` | Límite de elementos por ejecución (`0` = sin límite). |

## FlareSolverr (opcional)

FilmAffinity puede devolver `403`, `429`, `503` o un reto de Cloudflare (Turnstile / JS challenge) a peticiones automáticas.
Si tienes [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr) disponible, el plugin puede usarlo para resolver el reto:

```bash
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped flaresolverr/flaresolverr:latest
```

En la configuración del plugin:

- **Modo:** `Fallback` (recomendado) intenta primero la petición directa y recurre a FlareSolverr únicamente si hay bloqueo (errores no bloqueantes como `404` no disparan FlareSolverr).
- **Modo:** `Always` manda todas las peticiones a FlareSolverr.
- **URL:** `http://localhost:8191` (el plugin añade `/v1` automáticamente).

Si el circuit breaker se abre (3 bloqueos consecutivos, tanto en modo directo como en modo `Always`), el plugin deja de hacer peticiones durante `CircuitBreakerCooldownMinutes` y lanza `FilmAffinityBlockedException` internamente, sin seguir machacando el sitio.

## Tarea programada

En **Panel de control → Tareas programadas → Actualizar puntuaciones de FilmAffinity** puedes ejecutarla a mano o cambiar su programación (por defecto, cada 24 horas).

La tarea:

- Recorre películas y series no virtuales de la biblioteca.
- Usa el ID de FilmAffinity si ya existe (si un ID explícito no devuelve ficha, lo respeta y no lo sobrescribe); si no tiene ID, busca primero por título original y hace fallback al título localizado mediante el matcher.
- Solo escribe cuando FilmAffinity devuelve una nota válida y con votos suficientes.
- **Nunca borra** una nota existente (TMDb/IMDb) si FilmAffinity muestra `"--"` o no alcanza `MinimumVotes`.
- Continúa con el resto de la biblioteca si un elemento puntual da error de red (`HttpRequestException`), y se detiene limpiamente por completo si FilmAffinity bloquea las peticiones (`FilmAffinityBlockedException`).

## Cómo funciona por dentro

- **Parser HTML** (`Parsing/FilmAffinityHtmlParser.cs`): soporta ficha clásica (`#movie-rat-avg`, `#movie-count-rat`, `dl.movie-info`), `itemprop`, JSON-LD (`aggregateRating.ratingValue/ratingCount`), layouts de búsqueda `div.se-it` / `div.movie-card` (incluidos selectores `.ye-w` y `.mc-year`) y redirección real a coincidencia única sin falsos positivos en búsquedas vacías.
- **Matcher** (`Matching/FilmAffinityMatcher.cs`): normaliza diacríticos y puntuación, quita sufijos `(Serie de TV)`, `(Miniserie de TV)`, `(C)`, etc., combina Levenshtein + similitud de Jaccard para evitar falsos positivos con secuelas, compara título y título original contra el título localizado y el original, aplica tolerancia de ±1 año y rechaza cortos/videojuegos para películas.
- **Caché** (`Caching/FilmAffinityCache.cs`): JSON persistente en `{DataFolder}/cache.json` (resuelto mediante `IApplicationPaths`), escritura atómica (temporal + `File.Replace`/`File.Move`) y TTL corto (máx. 24 h) para búsquedas sin resultados.
- **Limitador** (`Client/FilmAffinityRateLimiter.cs`): `SemaphoreSlim`, retardo con jitter y estado de circuit breaker thread-safe.
- **Cliente** (`Client/FilmAffinityClient.cs`): cabeceras de navegador real, detección precisa de bloqueos/Cloudflare, integración con FlareSolverr y caché.

## Compilación y tests

Requisitos: **.NET SDK 8.0** (o superior con el runtime ASP.NET Core 8; el proyecto de tests declara `RollForward=LatestMajor` para ejecutarse también en entornos con .NET 10).

```bash
dotnet restore
dotnet build -c Release
dotnet test -c Release --verbosity normal
```

La suite cuenta con **130 tests unitarios 100 % offline** (usan fixtures HTML y `HttpMessageHandler` simulados; no se realiza ninguna petición real a FilmAffinity).

Verificación del empaquetado: el output del plugin debe contener `Jellyfin.Plugin.FilmAffinity.dll` y `HtmlAgilityPack.dll`, y **no** debe contener `MediaBrowser.*.dll` ni ningún otro `Jellyfin.*.dll` distinto del propio plugin (por eso las `PackageReference` de Jellyfin usan `ExcludeAssets="runtime"`).

## Estructura del repositorio

```text
Jellyfin.Plugin.FilmAffinity.sln
build.yaml                     # metadatos para jprm
manifest.json                  # repositorio de plugins de Jellyfin
Jellyfin.Plugin.FilmAffinity/
  Plugin.cs
  PluginServiceRegistrator.cs
  Configuration/               # PluginConfiguration + configPage.html
  Client/                      # cliente HTTP, FlareSolverr, limitador, detector de bloqueos
  Caching/                     # caché JSON persistente
  Parsing/                     # parser HTML
  Matching/                    # motor de coincidencias y orden de títulos
  Models/                      # DTOs
  Providers/                   # IRemoteMetadataProvider (Movie/Series), IExternalId, IExternalUrlProvider
  Tasks/                       # tarea programada
Jellyfin.Plugin.FilmAffinity.Tests/
.github/workflows/ci.yml
.github/workflows/release.yml
```

## Avisos

- Este plugin hace **scraping** de FilmAffinity. No está afiliado a FilmAffinity ni a Jellyfin.
- FilmAffinity puede cambiar su HTML o bloquear peticiones en cualquier momento; para eso están la caché, el limitador y FlareSolverr.
- Usa el plugin de forma responsable y respeta los términos de servicio del sitio.
