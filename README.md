**English** | [Español](README.es.md)

# Jellyfin.Plugin.FilmAffinity

A **[FilmAffinity](https://www.filmaffinity.com/)** metadata plugin for **Jellyfin 10.10.x** (.NET 8).

- **Plugin GUID:** `b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40`
- **Version:** `1.0.0.0`
- **Target ABI:** `10.10.0.0`
- **Category:** Metadata

## What the plugin does

This plugin is intentionally **minimalist**: it only fetches two fields from FilmAffinity.

1. **`CommunityRating`** — the FilmAffinity average community rating (0–10).
2. **`ProviderIds["FilmAffinity"]`** — the FilmAffinity ID, which also provides the **external link** to the item's FilmAffinity page (using the configured locale) and the **external ID** shown on the item details screen.

Supported item types:

- **Movies** (`Movie`).
- **TV Series at series level** (`Series`). Seasons and episodes are left untouched.

### What the plugin does NOT do

It **never** overwrites `Name`, `Overview`, `ProductionYear`, genres, cast, studios, posters, or backdrops. All of those remain populated by **TMDb** (or your primary metadata fetcher). Nor does it download images—it only exposes FilmAffinity thumbnail URLs in the manual "Identify" search results.

## Installation

### Option A: Plugin Repository (recommended)

1. In Jellyfin, open **Dashboard → Plugins → Repositories**.
2. Add the repository manifest URL:
   `https://raw.githubusercontent.com/SkynetKai/jellyfin-plugin-filmaffinity/main/manifest.json`
3. Open **Plugins → Catalog**, search for **FilmAffinity**, and install it.
4. Restart Jellyfin.

### Option B: Manual installation

1. Download the latest release ZIP (`Jellyfin.Plugin.FilmAffinity_<version>.zip`) from [Releases](https://github.com/SkynetKai/jellyfin-plugin-filmaffinity/releases).
2. Create a `plugins/FilmAffinity` directory inside your Jellyfin configuration folder:
   - Linux: `/config/plugins/FilmAffinity/`
   - Windows: `%LOCALAPPDATA%\jellyfin\plugins\FilmAffinity\` or `C:\ProgramData\Jellyfin\Server\plugins\FilmAffinity\`
   - Docker: `/config/plugins/FilmAffinity/`
3. Extract `Jellyfin.Plugin.FilmAffinity.dll` and `HtmlAgilityPack.dll` into that folder.
4. Restart Jellyfin.

## Library Metadata Priority Setup (Important)

To keep FilmAffinity ratings while still getting synopsis, cast, and artwork from TMDb:

1. Go to **Dashboard → Libraries**, open your Movies or TV Shows library settings (**Manage library → Edit**).
2. Scroll to **Metadata fetchers**.
3. Enable both **FilmAffinity** and **TMDb**.
4. Drag **FilmAffinity** **above** **TMDb** so it runs first.
5. Save and refresh metadata for your library (or specific items).

Because FilmAffinity runs first (and exposes `Order = 0`), it sets `CommunityRating` and `ProviderIds["FilmAffinity"]`, and TMDb fills in all remaining empty metadata fields without overwriting the FilmAffinity rating.

## Plugin Configuration

Settings are available under **Dashboard → Plugins → FilmAffinity**.

| Setting | Default | Description |
| --- | --- | --- |
| `Locale` | `es` | FilmAffinity site locale (`es`, `en`, `ar`, `mx`, `cl`, `co`, `uy`, `pe`, `ec`, `ve`). Controls both URLs and `Accept-Language`. |
| `RequestDelayMs` | `1500` | Minimum delay between consecutive HTTP requests (>= 250 ms). A random 0–30% jitter is added. |
| `CacheTtlDays` | `7` | Persistent disk cache lifetime in days. `0` bypasses cache hits without deleting stored entries. |
| `MinimumVotes` | `0` | Minimum vote count required to apply a rating. Below this threshold, existing ratings are preserved. |
| `MinimumMatchScore` | `0.72` | Matching confidence threshold (0.1–1.0). |
| `FlareSolverrMode` | `Fallback` | `Disabled`, `Fallback` (only when blocked), or `Always`. |
| `FlareSolverrUrl` | `""` | Base URL for FlareSolverr (automatically appends `/v1` if omitted). |
| `FlareSolverrTimeoutMs` | `60000` | Request timeout for FlareSolverr (>= 5000 ms). |
| `CircuitBreakerCooldownMinutes` | `15` | Cooldown window after consecutive blocks (>= 1 min). |
| `EnableScheduledTask` | `true` | Enables the scheduled rating refresh task. |
| `ScheduledTaskMaxItemsPerRun` | `0` | Maximum items processed per scheduled run (`0` = unlimited). |

## FlareSolverr (Optional)

FilmAffinity may return HTTP `403`, `429`, `503`, or a Cloudflare Turnstile/JS challenge to automated requests.
If you run [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr), the plugin can route blocked requests through it:

```bash
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped flaresolverr/flaresolverr:latest
```

In the plugin settings:

- **Mode:** `Fallback` (recommended) attempts direct requests first and only calls FlareSolverr when blocked (non-blocking errors like `404` do not trigger FlareSolverr).
- **Mode:** `Always` routes all requests through FlareSolverr.
- **URL:** `http://localhost:8191` (the plugin appends `/v1` automatically).

If the circuit breaker opens (3 consecutive blocks in either direct or `Always` mode), the plugin pauses outbound requests for `CircuitBreakerCooldownMinutes` and throws `FilmAffinityBlockedException` internally rather than hammering the site.

## Scheduled Task

Under **Dashboard → Scheduled Tasks → Actualizar puntuaciones de FilmAffinity**, you can run the refresh task manually or customize its schedule (defaults to every 24 hours).

Task behavior:

- Iterates over non-virtual `Movie` and `Series` items in your libraries.
- Reuses an existing `FilmAffinity` provider ID when present (if an explicit ID yields no page, it respects it and does not overwrite it via title search); otherwise searches by original title first, falling back to localized title.
- Updates `CommunityRating` and `ProviderIds["FilmAffinity"]` only when FilmAffinity returns a valid rating meeting `MinimumVotes`.
- **Never clears or overwrites** an existing TMDb/IMDb rating if FilmAffinity shows `"--"` or has fewer votes than `MinimumVotes`.
- Continues to the next item on isolated per-item network errors (`HttpRequestException`), and aborts remaining items cleanly if FilmAffinity blocks requests (`FilmAffinityBlockedException`).

## How It Works Under the Hood

- **HTML Parser** (`Parsing/FilmAffinityHtmlParser.cs`): supports classic film pages (`#movie-rat-avg`, `#movie-count-rat`, `dl.movie-info`), `itemprop` attributes, JSON-LD (`aggregateRating.ratingValue/ratingCount`), search layouts (`div.se-it` / `div.movie-card`, including `.ye-w` and `.mc-year` selectors), and single-match redirects without false positives on empty search results.
- **Matcher** (`Matching/FilmAffinityMatcher.cs`): normalizes diacritics and punctuation, strips FilmAffinity suffixes (`(Serie de TV)`, `(Miniserie de TV)`, `(C)`, etc.), combines Levenshtein + Jaccard token similarity to reject sequels, matches against both localized and original titles, enforces ±1 year tolerance, and filters out short films/games for movie lookups.
- **Disk Cache** (`Caching/FilmAffinityCache.cs`): thread-safe JSON persistence at `{DataFolder}/cache.json` (resolved via `IApplicationPaths`), atomic file writes (temp file + `File.Replace`/`File.Move`), and short negative-search TTL (max 24h).
- **Rate Limiter** (`Client/FilmAffinityRateLimiter.cs`): `SemaphoreSlim`-gated delay with jitter plus a thread-safe circuit breaker.
- **HTTP Client** (`Client/FilmAffinityClient.cs`): realistic browser headers, Cloudflare/anti-bot block detection, FlareSolverr integration, and disk caching.

## Building and Testing

Requirements: **.NET SDK 8.0** (or newer with ASP.NET Core 8 runtime; the test project specifies `RollForward=LatestMajor` so it also runs on .NET 10 hosts).

```bash
dotnet restore
dotnet build -c Release
dotnet test -c Release --verbosity normal
```

The test suite includes **130 100%-offline unit tests** using HTML fixtures and mocked `HttpMessageHandler` instances—no live requests are ever sent to FilmAffinity.

Packaging check: the plugin build output must contain `Jellyfin.Plugin.FilmAffinity.dll` and `HtmlAgilityPack.dll`, and must **not** contain `MediaBrowser.*.dll` or any `Jellyfin.*.dll` other than the plugin itself (enforced via `ExcludeAssets="runtime"` on Jellyfin NuGet packages).

## Repository Structure

```text
Jellyfin.Plugin.FilmAffinity.sln
build.yaml                     # jprm plugin metadata
manifest.json                  # Jellyfin plugin repository manifest
Jellyfin.Plugin.FilmAffinity/
  Plugin.cs
  PluginServiceRegistrator.cs
  Configuration/               # PluginConfiguration + configPage.html
  Client/                      # HTTP client, FlareSolverr, rate limiter, block detector
  Caching/                     # persistent JSON disk cache
  Parsing/                     # HTML parser
  Matching/                    # matching engine & search title order helper
  Models/                      # DTOs
  Providers/                   # IRemoteMetadataProvider (Movie/Series), IExternalId, IExternalUrlProvider
  Tasks/                       # scheduled library refresh task
Jellyfin.Plugin.FilmAffinity.Tests/
.github/workflows/ci.yml
.github/workflows/release.yml
```

## Disclaimer

- This plugin **scrapes** FilmAffinity and is not affiliated with FilmAffinity or Jellyfin.
- FilmAffinity may change its HTML structure or rate-limit/block automated traffic at any time; the cache, rate limiter, circuit breaker, and optional FlareSolverr support are built to mitigate this.
- Use responsibly and respect the site's terms of service.
