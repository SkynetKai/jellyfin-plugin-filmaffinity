using System.Reflection;
using Jellyfin.Plugin.FilmAffinity;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class PluginManifestTests
{
    private const string ExpectedGuid = "b8c3f4a1-7e2d-4c9b-9a51-3f6e8d1c2b40";
    private const string ConfigPageResource = "Jellyfin.Plugin.FilmAffinity.Configuration.configPage.html";

    [Fact]
    public void PluginId_IsStable()
    {
        Assert.Equal(Guid.Parse(ExpectedGuid), Plugin.PluginId);
    }

    [Fact]
    public void ConfigPage_IsEmbeddedWithExpectedName()
    {
        var names = typeof(Plugin).Assembly.GetManifestResourceNames();

        Assert.Contains(ConfigPageResource, names);
    }

    [Fact]
    public void ConfigPage_UsesStableGuidAndJellyfinApiClient()
    {
        var assembly = typeof(Plugin).Assembly;
        using var stream = assembly.GetManifestResourceStream(ConfigPageResource);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream!);
        var html = reader.ReadToEnd();

        Assert.Contains(ExpectedGuid, html, StringComparison.Ordinal);
        Assert.Contains("getPluginConfiguration", html, StringComparison.Ordinal);
        Assert.Contains("updatePluginConfiguration", html, StringComparison.Ordinal);
        Assert.Contains("Dashboard.showLoadingMsg", html, StringComparison.Ordinal);
        Assert.Contains("Dashboard.hideLoadingMsg", html, StringComparison.Ordinal);
        Assert.Contains("Number.isNaN", html, StringComparison.Ordinal);
        Assert.Contains("page.querySelector", html, StringComparison.Ordinal);
        Assert.Contains("normalizeFlareSolverrMode", html, StringComparison.Ordinal);

        // Todos los campos de configuración deben estar presentes en la página.
        foreach (var field in new[]
                 {
                     "Locale", "RequestDelayMs", "CacheTtlDays", "MinimumVotes", "MinimumMatchScore",
                     "FlareSolverrMode", "FlareSolverrUrl", "FlareSolverrTimeoutMs",
                     "CircuitBreakerCooldownMinutes", "MaxRequestsPerHour", "EnableScheduledTask", "ScheduledTaskMaxRequestsPerRun"
                 })
        {
            Assert.Contains("config." + field, html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ConfigPage_DoesNotDuplicateInputLabels()
    {
        var assembly = typeof(Plugin).Assembly;
        using var stream = assembly.GetManifestResourceStream(ConfigPageResource);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream!);
        var html = reader.ReadToEnd();

        var inputTags = html.Split('\n')
            .Where(line => line.Contains("is=\"emby-input\"", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(inputTags);
        Assert.All(inputTags, line => Assert.DoesNotContain("label=", line, StringComparison.Ordinal));
    }

    [Fact]
    public void PluginAssembly_HasExpectedFileName()
    {
        Assert.Equal("Jellyfin.Plugin.FilmAffinity.dll", Path.GetFileName(typeof(Plugin).Assembly.Location));
    }

    [Fact]
    public void PluginConfiguration_HasSafeAntiBlockDefaultsAndClampsHourlyLimit()
    {
        var config = new PluginConfiguration();

        Assert.Equal(5000, config.RequestDelayMs);
        Assert.Equal(30, config.CacheTtlDays);
        Assert.Equal(120, config.CircuitBreakerCooldownMinutes);
        Assert.Equal(50, config.MaxRequestsPerHour);
        Assert.Equal(50, config.ScheduledTaskMaxRequestsPerRun);

        config.MaxRequestsPerHour = -5;
        Assert.Equal(0, config.Normalize().MaxRequestsPerHour);
    }
}
