using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Jellyfin.Plugin.FilmAffinity.Caching;
using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Parsing;
using Jellyfin.Plugin.FilmAffinity.Tests.Fakes;
using Jellyfin.Plugin.FilmAffinity.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public sealed class FilmAffinityClientTests : IDisposable
{
    private const string FilmAffinityClientName = FilmAffinityClient.HttpClientName;
    private const string FlareClientName = FilmAffinityClient.FlareSolverrClientName;

    private readonly string _directory;

    public FilmAffinityClientTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "ff-client-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public async Task GetFilmDetails_SendsBrowserHeadersAndExpectedUrl()
    {
        var handler = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, handler);
        var client = CreateClient(factory, new PluginConfiguration { Locale = "es" });

        var details = await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal(8.4f, details!.Rating!.Value, 3);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://www.filmaffinity.com/es/film123456.html", request.RequestUri!.ToString());
        Assert.Contains("Mozilla", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
        Assert.Contains("es-ES", request.Headers.AcceptLanguage.ToString(), StringComparison.Ordinal);
        Assert.Equal("https://www.filmaffinity.com/", request.Headers.Referrer?.ToString());
    }

    [Fact]
    public async Task GetFilmDetails_SendsRequestAsHttp11()
    {
        // Cloudflare devuelve 403 a HTTP/2 desde el servidor Linux del usuario y 200 a HTTP/1.1.
        var handler = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, handler);
        var client = CreateClient(factory, new PluginConfiguration { Locale = "es" });

        await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpVersion.Version11, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, request.VersionPolicy);
    }

    [Fact]
    public async Task Search_UsesLocaleAndEscapedQuery()
    {
        var handler = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SearchResultsPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, handler);
        var client = CreateClient(factory, new PluginConfiguration { Locale = "mx" });

        var results = await client.SearchAsync("El padrino", CancellationToken.None);

        Assert.Equal(3, results.Count);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://www.filmaffinity.com/mx/search.php?stext=El%20padrino&stype=title",
            request.RequestUri!.AbsoluteUri);
        Assert.Contains("es-MX", request.Headers.AcceptLanguage.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFilmDetails_SecondCall_IsServedFromCache()
    {
        var handler = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, handler);
        var client = CreateClient(factory, new PluginConfiguration { CacheTtlDays = 7 });

        await client.GetFilmDetailsAsync("123456", CancellationToken.None);
        await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task FallbackMode_UsesFlareSolverrWhenDirectRequestIsBlocked()
    {
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(
            FilmAffinityFixtures.CloudflareChallengePage,
            HttpStatusCode.Forbidden));
        var flareJson = JsonSerializer.Serialize(new
        {
            status = "ok",
            solution = new
            {
                status = 200,
                response = FilmAffinityFixtures.SpanishFilmPage
            }
        });
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json(flareJson));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Fallback,
            FlareSolverrUrl = "http://localhost:8191"
        };
        var client = CreateClient(factory, config);

        var details = await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal(8.4f, details!.Rating!.Value, 3);
        Assert.Equal(1, direct.CallCount);
        Assert.Equal(1, flare.CallCount);
        Assert.Equal("http://localhost:8191/v1", flare.Requests[0].RequestUri!.ToString());
        Assert.Contains("request.get", flare.RequestBodies[0], StringComparison.Ordinal);
        Assert.Contains("maxTimeout", flare.RequestBodies[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task FallbackMode_WithoutFlareSolverrUrl_ThrowsBlockedException()
    {
        var direct = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration { FlareSolverrMode = FlareSolverrMode.Fallback };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
    }

    [Fact]
    public async Task AlwaysMode_DoesNotCallFilmAffinityDirectly()
    {
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var flareJson = JsonSerializer.Serialize(new
        {
            status = "ok",
            solution = new { status = 200, response = FilmAffinityFixtures.SpanishFilmPage }
        });
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json(flareJson));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Always,
            FlareSolverrUrl = "http://flaresolverr:8191"
        };
        var client = CreateClient(factory, config);

        var details = await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal(0, direct.CallCount);
        Assert.Equal(1, flare.CallCount);
    }

    [Fact]
    public async Task AlwaysMode_WithoutFlareSolverrUrl_ThrowsBlockedException()
    {
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration { FlareSolverrMode = FlareSolverrMode.Always };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(0, direct.CallCount);
    }

    [Fact]
    public async Task DisabledMode_DoesNotUseFlareSolverr()
    {
        var direct = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json("{\"status\":\"ok\"}"));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            FlareSolverrUrl = "http://localhost:8191"
        };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(1, direct.CallCount);
        Assert.Equal(0, flare.CallCount);
    }

    [Fact]
    public async Task CloudflareChallengeWithHttp200_IsTreatedAsBlocked()
    {
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.CloudflareChallengePage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration { FlareSolverrMode = FlareSolverrMode.Disabled };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
    }

    [Fact]
    public async Task FlareSolverrReturningChallenge_IsTreatedAsBlocked()
    {
        var direct = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var flareJson = JsonSerializer.Serialize(new
        {
            status = "ok",
            solution = new { status = 200, response = FilmAffinityFixtures.CloudflareChallengePage }
        });
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json(flareJson));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Fallback,
            FlareSolverrUrl = "http://localhost:8191"
        };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
    }

    [Fact]
    public async Task FallbackMode_DoesNotCallFlareSolverrOnHttp404()
    {
        var direct = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json("{\"status\":\"ok\"}"));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Fallback,
            FlareSolverrUrl = "http://localhost:8191"
        };
        var client = CreateClient(factory, config);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));

        Assert.Equal(1, direct.CallCount);
        Assert.Equal(0, flare.CallCount);
    }

    [Fact]
    public async Task AlwaysMode_OpensCircuitBreakerAfterRepeatedFlareSolverrFailures()
    {
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json("{\"status\":\"error\",\"message\":\"boom\"}"));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Always,
            FlareSolverrUrl = "http://localhost:8191",
            CircuitBreakerCooldownMinutes = 15
        };
        var client = CreateClient(factory, config);

        for (var i = 0; i < FilmAffinityRateLimiter.BlockThreshold; i++)
        {
            await Assert.ThrowsAsync<FilmAffinityBlockedException>(
                () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        }

        Assert.Equal(FilmAffinityRateLimiter.BlockThreshold, flare.CallCount);
        Assert.Equal(0, direct.CallCount);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));

        // El circuito está abierto: no se llama ni a FlareSolverr ni a FilmAffinity.
        Assert.Equal(FilmAffinityRateLimiter.BlockThreshold, flare.CallCount);
        Assert.Equal(0, direct.CallCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.OK, "challenge")]
    public async Task ExplicitBlock_OpensCircuitImmediately_AndSkipsSubsequentHttpCalls(
        HttpStatusCode statusCode,
        string mode)
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var direct = new RecordingHttpMessageHandler(_ => mode == "challenge"
            ? RecordingHttpMessageHandler.Html(FilmAffinityFixtures.CloudflareChallengePage, statusCode)
            : new HttpResponseMessage(statusCode));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            CircuitBreakerCooldownMinutes = 120
        };
        var client = CreateClient(factory, config, time, out var limiter);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));

        Assert.Equal(1, direct.CallCount);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(120), limiter.CircuitOpenUntil);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("654321", CancellationToken.None));

        Assert.Equal(1, direct.CallCount);
    }

    [Fact]
    public async Task Http429_WithLargerRetryAfter_UsesRetryAfterForCooldown()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var call = 0;
        var direct = new RecordingHttpMessageHandler(_ =>
        {
            call++;
            if (call == 1)
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(300));
                return response;
            }

            return RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage);
        });
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            CircuitBreakerCooldownMinutes = 120
        };
        var client = CreateClient(factory, config, time, out var limiter);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));

        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(300), limiter.CircuitOpenUntil);

        time.Advance(TimeSpan.FromMinutes(299));
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(1, direct.CallCount);

        time.Advance(TimeSpan.FromMinutes(2));
        var details = await client.GetFilmDetailsAsync("123456", CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(2, direct.CallCount);
    }

    [Fact]
    public async Task Http429_WithShorterRetryAfter_PreservesConfiguredCooldown()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var direct = new RecordingHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(64));
            return response;
        });
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            CircuitBreakerCooldownMinutes = 120
        };
        var client = CreateClient(factory, config, time, out var limiter);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));

        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(120), limiter.CircuitOpenUntil);
    }

    [Fact]
    public async Task CircuitBreaker_DoublesCooldownOnConsecutiveBlocks_CapsAt24Hours_AndResetsOnSuccess()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var shouldSucceed = false;
        var direct = new RecordingHttpMessageHandler(_ => shouldSucceed
            ? RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage)
            : new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            CircuitBreakerCooldownMinutes = 120,
            CacheTtlDays = 0
        };
        var client = CreateClient(factory, config, time, out var limiter);

        // 1er bloqueo: 120 min (2 h)
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(1, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(120), limiter.CircuitOpenUntil);

        // 2º bloqueo tras expirar sin éxito intermedio: 240 min (4 h)
        time.Advance(TimeSpan.FromMinutes(121));
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(2, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(240), limiter.CircuitOpenUntil);

        // 3er bloqueo sin éxito intermedio: 480 min (8 h)
        time.Advance(TimeSpan.FromMinutes(241));
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(3, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(480), limiter.CircuitOpenUntil);

        // 4º bloqueo sin éxito intermedio: 960 min (16 h)
        time.Advance(TimeSpan.FromMinutes(481));
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(4, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(960), limiter.CircuitOpenUntil);

        // 5º bloqueo sin éxito intermedio: 1920 min -> tope de 24 h (1440 min)
        time.Advance(TimeSpan.FromMinutes(961));
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(5, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromHours(24), limiter.CircuitOpenUntil);

        // Una petición correcta reinicia el contador de backoff a 1x.
        time.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        shouldSucceed = true;
        var details = await client.GetFilmDetailsAsync("123456", CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(0, limiter.ConsecutiveCircuitOpens);

        shouldSucceed = false;
        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(1, limiter.ConsecutiveCircuitOpens);
        Assert.Equal(time.GetUtcNow() + TimeSpan.FromMinutes(120), limiter.CircuitOpenUntil);
    }

    [Fact]
    public async Task Timeouts_RequireBlockThresholdBeforeOpeningCircuit()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var direct = new RecordingHttpMessageHandler(_ => throw new TaskCanceledException("Simulated timeout"));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            CircuitBreakerCooldownMinutes = 120
        };
        var client = CreateClient(factory, config, time, out var limiter);

        for (var i = 0; i < FilmAffinityRateLimiter.BlockThreshold - 1; i++)
        {
            await Assert.ThrowsAsync<FilmAffinityBlockedException>(
                () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
            Assert.Null(limiter.CircuitOpenUntil);
        }

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(FilmAffinityRateLimiter.BlockThreshold, direct.CallCount);
        Assert.NotNull(limiter.CircuitOpenUntil);

        await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("123456", CancellationToken.None));
        Assert.Equal(FilmAffinityRateLimiter.BlockThreshold, direct.CallCount);
    }

    [Fact]
    public async Task MaxRequestsPerHour_EnforcesGlobalSlidingWindow_WithoutOpeningCircuitOrCallingFallback()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json("{\"status\":\"ok\"}"));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Fallback,
            FlareSolverrUrl = "http://localhost:8191",
            MaxRequestsPerHour = 2,
            CacheTtlDays = 0
        };
        var client = CreateClient(factory, config, time, out var limiter);

        await client.GetFilmDetailsAsync("111111", CancellationToken.None);
        await client.GetFilmDetailsAsync("222222", CancellationToken.None);

        Assert.Equal(2, direct.CallCount);
        Assert.Equal(2, client.NetworkRequestCount);
        Assert.Equal(2, limiter.RequestsInCurrentWindow);

        var blocked = await Assert.ThrowsAsync<FilmAffinityBlockedException>(
            () => client.GetFilmDetailsAsync("333333", CancellationToken.None));

        Assert.True(blocked.IsLocalBudgetLimit);
        Assert.NotNull(blocked.RetryAfter);
        Assert.True(blocked.RetryAfter!.Value > TimeSpan.Zero);
        Assert.Equal(2, direct.CallCount);
        Assert.Equal(0, flare.CallCount);
        Assert.Equal(2, client.NetworkRequestCount);
        Assert.Null(limiter.CircuitOpenUntil);

        // Pasada la ventana de 1 hora vuelve a permitir peticiones.
        time.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        var details = await client.GetFilmDetailsAsync("333333", CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(3, direct.CallCount);
        Assert.Equal(3, client.NetworkRequestCount);
    }

    [Fact]
    public async Task MaxRequestsPerHour_Zero_DisablesHourlyLimit()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var direct = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, direct);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Disabled,
            MaxRequestsPerHour = 0,
            CacheTtlDays = 0
        };
        var client = CreateClient(factory, config, time, out _);

        for (var i = 1; i <= 5; i++)
        {
            await client.GetFilmDetailsAsync($"10000{i}", CancellationToken.None);
        }

        Assert.Equal(5, direct.CallCount);
    }

    [Fact]
    public async Task RateLimiter_AppliesDelayWithJitterBetweenRequests()
    {
        var delays = new List<TimeSpan>();
        var limiter = new FilmAffinityRateLimiter(
            TimeProvider.System,
            (delay, _) =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            },
            new Random(7),
            () => new PluginConfiguration { RequestDelayMs = 1000 });

        await limiter.WaitForTurnAsync(CancellationToken.None);
        await limiter.WaitForTurnAsync(CancellationToken.None);
        await limiter.WaitForTurnAsync(CancellationToken.None);

        Assert.Equal(2, delays.Count);
        Assert.All(delays, delay => Assert.InRange(delay.TotalMilliseconds, 1000, 1301));
    }

    [Fact]
    public void RateLimiter_CircuitBreakerExpiresAfterCooldown()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var limiter = new FilmAffinityRateLimiter(
            time,
            (_, _) => Task.CompletedTask,
            new Random(1),
            () => new PluginConfiguration { CircuitBreakerCooldownMinutes = 15 });

        for (var i = 0; i < FilmAffinityRateLimiter.BlockThreshold; i++)
        {
            limiter.ReportBlock();
        }

        Assert.NotNull(limiter.CircuitOpenUntil);
        Assert.Throws<FilmAffinityBlockedException>(limiter.EnsureCircuitClosed);

        time.Advance(TimeSpan.FromMinutes(16));

        limiter.EnsureCircuitClosed();
        Assert.Null(limiter.CircuitOpenUntil);
    }

    [Theory]
    [InlineData("http://localhost:8191", "http://localhost:8191/v1")]
    [InlineData("http://localhost:8191/", "http://localhost:8191/v1")]
    [InlineData("http://localhost:8191/v1", "http://localhost:8191/v1")]
    [InlineData("localhost:8191", "http://localhost:8191/v1")]
    [InlineData("https://flare.example.com/base/", "https://flare.example.com/base/v1")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeFlareSolverrUrl_AddsSchemeAndVersion(string? input, string? expected)
    {
        Assert.Equal(expected, FilmAffinityClient.NormalizeFlareSolverrUrl(input));
    }

    [Theory]
    [InlineData("123456", "123456")]
    [InlineData("film123456.html", "123456")]
    [InlineData("https://www.filmaffinity.com/es/film987654.html", "987654")]
    [InlineData(" 777777 ", "777777")]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void NormalizeFilmId_ExtractsDigits(string input, string? expected)
    {
        Assert.Equal(expected, FilmAffinityClient.NormalizeFilmId(input));
    }

    [Theory]
    [InlineData("es", "https://www.filmaffinity.com/es/film123456.html")]
    [InlineData("mx", "https://www.filmaffinity.com/mx/film123456.html")]
    [InlineData("desconocido", "https://www.filmaffinity.com/es/film123456.html")]
    public void BuildFilmUrl_UsesValidatedLocale(string locale, string expected)
    {
        Assert.Equal(expected, FilmAffinityClient.BuildFilmUrl(locale, "123456"));
    }

    [Fact]
    public void BuildSearchUrl_EscapesQuery()
    {
        Assert.Equal(
            "https://www.filmaffinity.com/es/search.php?stext=El%20padrino%20%26%20co&stype=title",
            FilmAffinityClient.BuildSearchUrl("es", "El padrino & co"));
    }

    [Fact]
    public async Task NetworkRequestCount_IgnoresCacheHitsAndCountsFailuresAndFallbacks()
    {
        var handler = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Html(FilmAffinityFixtures.SpanishFilmPage));
        var factory = new StubHttpClientFactory().Map(FilmAffinityClientName, handler);
        var client = CreateClient(factory, new PluginConfiguration { Locale = "es", CacheTtlDays = 7 });

        Assert.Equal(0, client.NetworkRequestCount);

        await client.GetFilmDetailsAsync("123456", CancellationToken.None);
        Assert.Equal(1, client.NetworkRequestCount);

        // Segundo acceso servido por caché: no consume petición de red.
        await client.GetFilmDetailsAsync("123456", CancellationToken.None);
        Assert.Equal(1, client.NetworkRequestCount);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task NetworkRequestCount_CountsBothDirectAndFlareSolverrRequests()
    {
        var direct = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var flareJson = JsonSerializer.Serialize(new
        {
            status = "ok",
            solution = new { status = 200, response = FilmAffinityFixtures.SpanishFilmPage }
        });
        var flare = new RecordingHttpMessageHandler(_ => RecordingHttpMessageHandler.Json(flareJson));
        var factory = new StubHttpClientFactory()
            .Map(FilmAffinityClientName, direct)
            .Map(FlareClientName, flare);
        var config = new PluginConfiguration
        {
            FlareSolverrMode = FlareSolverrMode.Fallback,
            FlareSolverrUrl = "http://localhost:8191"
        };
        var client = CreateClient(factory, config);

        await client.GetFilmDetailsAsync("123456", CancellationToken.None);

        // Petición directa (bloqueada) + petición real a FlareSolverr.
        Assert.Equal(2, client.NetworkRequestCount);
    }

    private FilmAffinityClient CreateClient(StubHttpClientFactory factory, PluginConfiguration configuration)
        => CreateClient(factory, configuration, TimeProvider.System, out _);

    private FilmAffinityClient CreateClient(
        StubHttpClientFactory factory,
        PluginConfiguration configuration,
        TimeProvider timeProvider,
        out FilmAffinityRateLimiter limiter)
    {
        var cache = new FilmAffinityCache(
            Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json"),
            timeProvider,
            NullLogger<FilmAffinityCache>.Instance);
        limiter = new FilmAffinityRateLimiter(
            timeProvider,
            (_, _) => Task.CompletedTask,
            new Random(3),
            () => configuration);
        return new FilmAffinityClient(
            factory,
            cache,
            limiter,
            new FilmAffinityHtmlParser(),
            NullLogger<FilmAffinityClient>.Instance,
            () => configuration);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Directorio temporal de tests.
        }
    }
}
