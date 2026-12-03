**English** | [Español](README.es.md)

# Jellyfin.Plugin.FilmAffinity

A **[FilmAffinity](https://www.filmaffinity.com/)** metadata plugin for **Jellyfin 12.4 or later** (.NET 10).

- **Plugin GUID:** `b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40`
- **Version:** `2.0.2.0`
- **Target ABI:** `12.4.0.0`
- **Category:** Metadata

## What the plugin does

The plugin only fetches two fields from FilmAffinity:

1. **`CommunityRating`** — FilmAffinity average rating (0–10).
2. **`ProviderIds["FilmAffinity"]`** — FilmAffinity ID, which also adds the **external link** (using the configured locale) and **external ID** on the item page.

Supported item types:

- **Movies** (`Movie`).
- **TV Series at series level** (`Series`). Seasons and episodes are left untouched.

How ratings are fetched:

- **Items without a FilmAffinity ID:** the rating and vote count are read directly from the FilmAffinity search result card (**1 HTTP request per item**).
- **Items with an existing FilmAffinity ID:** the plugin fetches the film detail page directly.

### What the plugin does NOT do

It never overwrites `Name`, `Overview`, `ProductionYear`, genres, cast, studios, posters, or backdrops. Those remain supplied by **TheMovieDb** (TMDb) or your primary metadata provider. It does not download images—it only exposes FilmAffinity thumbnail URLs in manual "Identify" search results.

## Requirements and Compatibility

- **Jellyfin 12.4 or later** (built against Jellyfin `12.4.0` packages, `targetAbi` `12.4.0.0`, `.NET 10`).

> [!IMPORTANT]
> Version `1.0.0.0` targeted Jellyfin 10.10 and remains listed in `manifest.json`. On **Jellyfin 12.x**, always install **2.x**—`1.0.0.0` installs without error on 12.x but fails at runtime.

Upgrading from `1.0.0.0`:

- **Disk cache:** the cache file includes a schema version, so upgrading from `1.0.0.0` automatically discards the old cache and rebuilds it.
- **Renamed option:** `ScheduledTaskMaxItemsPerRun` was renamed to `ScheduledTaskMaxRequestsPerRun`.

## Installation

### Option A: Plugin Repository (recommended)

1. In Jellyfin, open **Dashboard → Plugins → Repositories**.
2. Add the repository manifest URL:
   `https://raw.githubusercontent.com/SkynetKai/jellyfin-plugin-filmaffinity/main/manifest.json`
3. Open **Plugins → Catalog**, search for **FilmAffinity**, and install version **2.x**.
4. Restart Jellyfin.

### Option B: Manual Installation

1. Download the `2.x` release ZIP (`Jellyfin.Plugin.FilmAffinity_<version>.zip`) from [Releases](https://github.com/SkynetKai/jellyfin-plugin-filmaffinity/releases).
2. Create a `plugins/FilmAffinity` directory inside your Jellyfin configuration folder:
   - Linux (Debian/Ubuntu package): `/var/lib/jellyfin/plugins/FilmAffinity/`
   - Windows: `%LOCALAPPDATA%\jellyfin\plugins\FilmAffinity\` or `C:\ProgramData\Jellyfin\Server\plugins\FilmAffinity\`
   - Docker: `/config/plugins/FilmAffinity/`
3. Extract `Jellyfin.Plugin.FilmAffinity.dll` and `HtmlAgilityPack.dll` into that folder.
4. Restart Jellyfin.

## Recommended Jellyfin Library Setup

To let FilmAffinity provide the rating while **TheMovieDb** (TMDb) still fills in synopsis, cast, and images:

1. Open **Dashboard → Libraries** and edit each **Movies** and **TV Shows** library (**Manage library → Edit**).
2. Scroll to **Metadata fetchers**.
3. Enable both **FilmAffinity** and **TheMovieDb**.
4. Place **FilmAffinity** **above** **TheMovieDb**.
5. Save and refresh metadata for your library (or selected items).

Because FilmAffinity runs first (with `Order = 0`), its `CommunityRating` and `ProviderIds["FilmAffinity"]` prevail, and TheMovieDb supplies all remaining metadata fields without overwriting the FilmAffinity rating.

## Plugin Configuration

Settings live under **Dashboard → Plugins → FilmAffinity** (the settings UI is currently in Spanish).

| Setting | Default | Description |
| --- | --- | --- |
| `Locale` | `es` | FilmAffinity site locale (`es`, `en`, `ar`, `mx`, `cl`, `co`, `uy`, `pe`, `ec`, `ve`). Controls URLs and `Accept-Language`. |
| `RequestDelayMs` | `5000` | Minimum delay between consecutive HTTP requests (`>= 250` ms). Adds 0–30% random jitter. |
| `CacheTtlDays` | `30` | Persistent disk cache lifetime in days (`>= 0`). `0` bypasses cache reads without deleting the file. |
| `MinimumVotes` | `0` | Minimum vote count required to apply a rating (`>= 0`). Below this threshold, existing ratings are preserved. |
| `MinimumMatchScore` | `0.72` | Matching confidence threshold (`0.1`–`1.0`). |
| `FlareSolverrMode` | `Fallback` | `Disabled`, `Fallback` (only when blocked), or `Always`. |
| `FlareSolverrUrl` | `""` | Base URL for FlareSolverr (`/v1` is appended automatically if omitted). |
| `FlareSolverrTimeoutMs` | `60000` | FlareSolverr request timeout in milliseconds (`>= 5000` ms). |
| `CircuitBreakerCooldownMinutes` | `120` | Base cooldown after a block (`>= 1` min); doubles progressively on consecutive blocks up to 24 h (resets on success) and honors larger `Retry-After` headers. |
| `MaxRequestsPerHour` | `50` | Global sliding-window limit of network requests per hour across metadata refreshes and the scheduled task (`0` = unlimited). Cached items do not count. |
| `EnableScheduledTask` | `true` | Enables the scheduled rating refresh task. |
| `ScheduledTaskMaxRequestsPerRun` | `50` | Maximum HTTP requests to FilmAffinity per scheduled task run (`0` = unlimited). Renamed from `ScheduledTaskMaxItemsPerRun`. Cached items do not count. |

## Transport and FlareSolverr (Optional)

The plugin intentionally forces **HTTP/1.1** (`HttpVersion.Version11`). Verified on 2026-12-02 from a Linux server: .NET receives `200` over HTTP/1.1, while HTTP/2 receives `403` from Cloudflare.

On networks where FilmAffinity still blocks direct requests (`403`, `429`, `503`, or a Cloudflare Turnstile/JS challenge), you can optionally use [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr):

```bash
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped flaresolverr/flaresolverr:latest
```

In the plugin settings:

- **`Disabled`:** direct requests only.
- **`Fallback` (recommended):** attempts direct requests first and calls FlareSolverr only on blocks (non-blocking errors like `404` do not trigger FlareSolverr).
- **`Always`:** routes all requests through FlareSolverr.
- **URL:** `http://localhost:8191` (`/v1` is appended automatically).

An explicit HTTP/Cloudflare block (`403`, `429`, `503`, or challenge HTML) opens the circuit breaker immediately for `CircuitBreakerCooldownMinutes` (or a larger `Retry-After` header) and doubles the cooldown progressively on consecutive blocks without a successful response (up to 24 h). Transient timeouts and FlareSolverr errors use a 3-failure threshold before opening the circuit. Additionally, `MaxRequestsPerHour` caps total outbound requests in a 1-hour sliding window across both Jellyfin metadata refreshes and the scheduled task.

## Scheduled Task

Under **Dashboard → Scheduled Tasks → Biblioteca → Actualizar puntuaciones de FilmAffinity** (the task name and category are in Spanish), you can run the refresh task manually or change its schedule (defaults to every 24 hours).

Task behavior:

- Iterates over non-virtual `Movie` and `Series` items.
- **Processes items without a FilmAffinity ID first**, so the request quota prioritizes unlinked items.
- **Respects `ScheduledTaskMaxRequestsPerRun`:** counts actual network requests to FilmAffinity (`0` = unlimited); items served from cache do not count, and remaining items wait for the next run.
- Items with an existing ID fetch the detail page (an explicit ID that returns no page is preserved and not overwritten by title search); items without an ID search by original title first (skipped when it is not in Latin script, e.g. Korean or Japanese, since FilmAffinity does not index it), fall back to localized title, and take the rating directly from the search card (1 request per matched item).
- Never clears or overwrites an existing rating if FilmAffinity shows `"--"` or has fewer votes than `MinimumVotes`.
- Skips isolated per-item network errors (`HttpRequestException`) and stops cleanly if blocked (`FilmAffinityBlockedException`).

## How It Works

- **HTML Parser** (`Parsing/FilmAffinityHtmlParser.cs`): parses search cards (`div.movie-card[data-movie-id]` with `.mc-title`, `.mc-year`, `.avg`, `.count`, `span.type`, and lazy-loaded `data-srcset` posters), detail pages (`#main-title`, `#movie-rat-avg`, `#movie-count-rat`, `dl.movie-info`, `itemprop`, JSON-LD), and single-match redirects without false positives on empty searches.
- **Matcher** (`Matching/FilmAffinityMatcher.cs`): matches localized title, original title (derived from FilmAffinity's poster filename slug on search cards), and year within `±1`; normalizes diacritics/punctuation, strips type suffixes, and combines Levenshtein + Jaccard similarity; discards short films, standalone episodes (`Episodio`/`Episode`), non-feature types (music videos/games), and opposite media types (series vs. movie).
- **Disk Cache** (`Caching/FilmAffinityCache.cs`): thread-safe JSON storage at `{DataFolder}/cache.json` (via `IApplicationPaths`), atomic file writes, reuse of fresh cached search cards when querying an item by ID, short negative-search TTL (max 24h), and schema versioning (upgrading from `1.0.0.0` automatically discards and rebuilds the cache).
- **Rate Limiter & Client** (`Client/FilmAffinityRateLimiter.cs`, `Client/FilmAffinityClient.cs`): `SemaphoreSlim`-gated delay with 0–30% jitter, global sliding-window hourly budget (`MaxRequestsPerHour`), thread-safe circuit breaker with immediate opening on explicit blocks, `Retry-After` support, and progressive backoff up to 24 h, forced HTTP/1.1 transport, browser headers, Cloudflare block detection, and optional FlareSolverr routing.

## Development and Testing

Requirements: **.NET SDK 10.0** (and the ASP.NET Core 10 runtime).

```bash
dotnet restore
dotnet build -c Release
dotnet test --filter "Category!=Live"
```

- **Offline tests (`--filter "Category!=Live"`):** run with no network access using trimmed real FilmAffinity HTML fixtures in `Jellyfin.Plugin.FilmAffinity.Tests/Fixtures/real/` (captured on 2026-12-02), synthetic fixtures, and mocked `HttpMessageHandler` instances.
- **Live tests (`--filter "Category=Live"`):** `LiveFilmAffinityTests.cs` sends real HTTP requests to FilmAffinity. These tests are only reliable on **Linux**: on **Windows**, Cloudflare blocks .NET's TLS fingerprint with HTTP `403` even when `curl` works.

Packaging check: the plugin build output must contain `Jellyfin.Plugin.FilmAffinity.dll` and `HtmlAgilityPack.dll`, and must not contain `MediaBrowser.*.dll` or any other `Jellyfin.*.dll` (enforced via `ExcludeAssets="runtime"`).

## Repository Structure

```text
Jellyfin.Plugin.FilmAffinity.sln
build.yaml                     # jprm plugin metadata
manifest.json                  # Jellyfin plugin repository manifest
Jellyfin.Plugin.FilmAffinity/
  Plugin.cs
  PluginServiceRegistrator.cs
  Configuration/               # PluginConfiguration + configPage.html
  Client/                      # HTTP/1.1 client, FlareSolverr, rate limiter, block detector
  Caching/                     # versioned JSON disk cache
  Parsing/                     # HTML parser
  Matching/                    # matching engine & search title order helper
  Models/                      # DTOs
  Providers/                   # IRemoteMetadataProvider (Movie/Series), IExternalId, IExternalUrlProvider
  Tasks/                       # scheduled library refresh task
Jellyfin.Plugin.FilmAffinity.Tests/
  Fixtures/real/               # trimmed real FilmAffinity HTML captures (2026-12-02)
  LiveFilmAffinityTests.cs     # live tests (Category=Live, Linux only)
.github/workflows/ci.yml
.github/workflows/release.yml
```

## Disclaimer

- This plugin scrapes FilmAffinity and is not affiliated with FilmAffinity or Jellyfin.
- FilmAffinity may change its HTML or block automated requests at any time; the cache, rate limiter, circuit breaker, and optional FlareSolverr support help mitigate this.
- Use responsibly and respect the site's terms of service.

## License

Released under the [MIT License](LICENSE).
