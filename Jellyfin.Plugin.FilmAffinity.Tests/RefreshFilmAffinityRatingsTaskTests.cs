using Jellyfin.Plugin.FilmAffinity.Client;
using Jellyfin.Plugin.FilmAffinity.Configuration;
using Jellyfin.Plugin.FilmAffinity.Matching;
using Jellyfin.Plugin.FilmAffinity.Models;
using Jellyfin.Plugin.FilmAffinity.Tasks;
using Jellyfin.Plugin.FilmAffinity.Tests.Fakes;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.FilmAffinity.Tests;

public class RefreshFilmAffinityRatingsTaskTests
{
    [Fact]
    public async Task RefreshItemAsync_ValidRating_UpdatesRatingAndProviderIdFromSearchCard()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = _ =>
            [
                new FilmAffinitySearchResult
                {
                    FilmAffinityId = "123456",
                    Title = "El padrino",
                    CleanTitle = "El padrino",
                    Year = 1972,
                    Rating = 8.4f,
                    VoteCount = 1000
                }
            ],
            DetailsResolver = _ => Details("123456", 1.0f, 1)
        };
        var config = new PluginConfiguration { MinimumVotes = 100, MinimumMatchScore = 0.72 };
        var task = new TestableTask(client, config);
        var movie = new Movie
        {
            Name = "El padrino",
            OriginalTitle = "The Godfather",
            ProductionYear = 1972,
            CommunityRating = 6.5f
        };

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Updated, outcome);
        Assert.Equal(8.4f, movie.CommunityRating!.Value, 3);
        Assert.Equal("123456", movie.ProviderIds["FilmAffinity"]);
        Assert.Single(task.UpdatedItems);

        // Sin ID solo se pide la búsqueda: la nota sale de la tarjeta.
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task RefreshItemAsync_ExistingId_UsesFilmPage()
    {
        var client = new FakeFilmAffinityClient { DetailsResolver = _ => Details("123456", 8.4f, 1000) };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 6.5f };
        movie.ProviderIds["FilmAffinity"] = "123456";

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Updated, outcome);
        Assert.Equal(["123456"], client.RequestedIds);
        Assert.Empty(client.RequestedQueries);
    }

    [Fact]
    public async Task RefreshItemAsync_NoRating_PreservesExistingRating()
    {
        var client = new FakeFilmAffinityClient
        {
            DetailsResolver = _ => new FilmAffinityFilmDetails
            {
                FilmAffinityId = "123456",
                Rating = null,
                VoteCount = 0,
                Title = "El padrino",
                Year = 1972
            }
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 7.2f };
        movie.ProviderIds["FilmAffinity"] = "123456";

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Skipped, outcome);
        Assert.Equal(7.2f, movie.CommunityRating!.Value, 3);
        Assert.Empty(task.UpdatedItems);
    }

    [Fact]
    public async Task RefreshItemAsync_TooFewVotes_PreservesExistingRating()
    {
        var client = new FakeFilmAffinityClient { DetailsResolver = _ => Details("123456", 8.4f, 5) };
        var config = new PluginConfiguration { MinimumVotes = 100 };
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 7.2f };
        movie.ProviderIds["FilmAffinity"] = "123456";

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Skipped, outcome);
        Assert.Equal(7.2f, movie.CommunityRating!.Value, 3);
        Assert.Empty(task.UpdatedItems);
    }

    [Fact]
    public async Task RefreshItemAsync_UnchangedRating_DoesNotPersist()
    {
        var client = new FakeFilmAffinityClient { DetailsResolver = _ => Details("123456", 8.4f, 1000) };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 8.4f };
        movie.ProviderIds["FilmAffinity"] = "123456";

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.NoChange, outcome);
        Assert.Empty(task.UpdatedItems);
    }

    [Fact]
    public async Task RefreshItemAsync_Blocked_ReturnsBlockedOutcome()
    {
        var client = new FakeFilmAffinityClient { ExceptionToThrow = new FilmAffinityBlockedException() };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 6.5f };

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Blocked, outcome);
        Assert.Equal(6.5f, movie.CommunityRating!.Value, 3);
    }

    [Fact]
    public async Task RefreshItemAsync_LocalBudgetLimit_ReturnsBudgetExhausted()
    {
        var client = new FakeFilmAffinityClient
        {
            ExceptionToThrow = new FilmAffinityBlockedException("Límite horario")
            {
                IsLocalBudgetLimit = true,
                RetryAfter = TimeSpan.FromMinutes(30)
            }
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 6.5f };

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.BudgetExhausted, outcome);
        Assert.Equal(6.5f, movie.CommunityRating!.Value, 3);
    }

    [Fact]
    public async Task ExecuteAsync_WhenBudgetExhausted_StopsCleanlyWithoutProcessingRemainingItems()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchExceptionResolver = query => query == "Pelicula uno"
                ? new FilmAffinityBlockedException("Límite horario") { IsLocalBudgetLimit = true }
                : null,
            SearchResolver = _ => []
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula uno", ProductionYear = 2001 },
            new Movie { Name = "Pelicula dos", ProductionYear = 2002 }
        ]);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        Assert.Equal(["Pelicula uno"], client.RequestedQueries);
        Assert.Equal(new[] { 100d }, progress.Values);
    }

    [Fact]
    public async Task RefreshItemAsync_FallsBackFromOriginalTitleToLocalizedName()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchResolver = query => query == "El viaje de Chihiro"
                ?
                [
                    new FilmAffinitySearchResult
                    {
                        FilmAffinityId = "777777",
                        Title = "El viaje de Chihiro",
                        CleanTitle = "El viaje de Chihiro",
                        Year = 2001,
                        Rating = 8.6f,
                        VoteCount = 500000
                    }
                ]
                : [],
            DetailsResolver = _ => Details("777777", 1.0f, 1)
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie
        {
            Name = "El viaje de Chihiro",
            OriginalTitle = "Sen to Chihiro no kamikakushi",
            ProductionYear = 2001
        };

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Updated, outcome);
        Assert.Equal(8.6f, movie.CommunityRating!.Value, 3);
        Assert.Equal(["Sen to Chihiro no kamikakushi", "El viaje de Chihiro"], client.RequestedQueries);
    }

    [Fact]
    public async Task RefreshItemAsync_HttpRequestException_ReturnsSkipped()
    {
        var client = new FakeFilmAffinityClient { ExceptionToThrow = new HttpRequestException("HTTP 404") };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie { Name = "El padrino", ProductionYear = 1972, CommunityRating = 6.5f };

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Skipped, outcome);
        Assert.Equal(6.5f, movie.CommunityRating!.Value, 3);
        Assert.Empty(task.UpdatedItems);
    }

    [Fact]
    public async Task RefreshItemAsync_ExistingIdWithoutDetails_DoesNotFallBackToTitleSearch()
    {
        var client = new FakeFilmAffinityClient { DetailsResolver = _ => null };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        var movie = new Movie
        {
            Name = "El padrino",
            OriginalTitle = "The Godfather",
            ProductionYear = 1972,
            CommunityRating = 7.2f
        };
        movie.ProviderIds["FilmAffinity"] = "123456";

        var outcome = await task.RefreshItemAsync(movie, config, CancellationToken.None);

        Assert.Equal(FilmAffinityRefreshOutcome.Skipped, outcome);
        Assert.Empty(client.RequestedQueries);
        Assert.Equal("123456", movie.ProviderIds["FilmAffinity"]);
        Assert.Equal(7.2f, movie.CommunityRating!.Value, 3);
    }

    [Fact]
    public async Task ExecuteAsync_WhenAnItemIsBlocked_AbortsRemainingItems()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchExceptionResolver = query => query == "Pelicula uno" ? new FilmAffinityBlockedException() : null,
            SearchResolver = _ => []
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula uno", ProductionYear = 2001 },
            new Movie { Name = "Pelicula dos", ProductionYear = 2002 }
        ]);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        Assert.Equal(["Pelicula uno"], client.RequestedQueries);
        Assert.Equal(new[] { 100d }, progress.Values);
    }

    [Fact]
    public async Task ExecuteAsync_HttpRequestExceptionOnOneItem_ContinuesWithRemainingItems()
    {
        var client = new FakeFilmAffinityClient
        {
            SearchExceptionResolver = query => query == "Pelicula uno" ? new HttpRequestException("HTTP 404") : null,
            SearchResolver = _ => []
        };
        var config = new PluginConfiguration();
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula uno", ProductionYear = 2001 },
            new Movie { Name = "Pelicula dos", ProductionYear = 2002 }
        ]);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        Assert.Equal(["Pelicula uno", "Pelicula dos"], client.RequestedQueries);
        Assert.Equal(100d, progress.Values[^1]);
    }

    [Fact]
    public async Task ExecuteAsync_WhenDisabled_DoesNothingAndReportsCompletion()
    {
        var client = new FakeFilmAffinityClient();
        var config = new PluginConfiguration { EnableScheduledTask = false };
        var task = new TestableTask(client, config);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        Assert.Equal(new[] { 100d }, progress.Values);
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task ExecuteAsync_StopsWhenNetworkRequestBudgetIsExhausted()
    {
        var client = new FakeFilmAffinityClient
        {
            CountRequestsAsNetwork = true,
            SearchResolver = _ => []
        };
        var config = new PluginConfiguration { ScheduledTaskMaxRequestsPerRun = 2 };
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula uno", ProductionYear = 2001 },
            new Movie { Name = "Pelicula dos", ProductionYear = 2002 },
            new Movie { Name = "Pelicula tres", ProductionYear = 2003 }
        ]);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        // Dos búsquedas = dos peticiones; la tercera queda para la próxima ejecución.
        Assert.Equal(["Pelicula uno", "Pelicula dos"], client.RequestedQueries);
        Assert.Equal(2, client.NetworkRequestCount);
        Assert.Equal(100d, progress.Values[^1]);
    }

    [Fact]
    public async Task ExecuteAsync_CacheServedItemsDoNotConsumeBudget()
    {
        var client = new FakeFilmAffinityClient
        {
            CountRequestsAsNetwork = true,
            SearchResolver = _ => []
        };
        client.CachedQueries.Add("Pelicula cacheada");
        var config = new PluginConfiguration { ScheduledTaskMaxRequestsPerRun = 1 };
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula cacheada", ProductionYear = 2001 },
            new Movie { Name = "Pelicula red uno", ProductionYear = 2002 },
            new Movie { Name = "Pelicula red dos", ProductionYear = 2003 }
        ]);
        var progress = new RecordingProgress();

        await task.ExecuteAsync(progress, CancellationToken.None);

        // La cacheada no consume cupo, así que se procesan ella y una petición de red; la tercera espera.
        Assert.Equal(["Pelicula cacheada", "Pelicula red uno"], client.RequestedQueries);
        Assert.Equal(1, client.NetworkRequestCount);
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesItemsWithoutFilmAffinityIdFirst()
    {
        var client = new FakeFilmAffinityClient
        {
            CountRequestsAsNetwork = true,
            SearchResolver = _ => [],
            DetailsResolver = _ => Details("999999", 8.0f, 1000)
        };
        var config = new PluginConfiguration { ScheduledTaskMaxRequestsPerRun = 1 };
        var task = new TestableTask(client, config);

        var conId = new Movie { Name = "Pelicula con id", ProductionYear = 2001 };
        conId.ProviderIds["FilmAffinity"] = "999999";
        task.ItemsToRefresh.Add(conId);
        task.ItemsToRefresh.Add(new Movie { Name = "Pelicula sin id", ProductionYear = 2002 });

        await task.ExecuteAsync(new RecordingProgress(), CancellationToken.None);

        // Primero los elementos sin ID (necesitan búsqueda) y solo uno por el cupo de 1 petición.
        Assert.Equal(["Pelicula sin id"], client.RequestedQueries);
        Assert.Empty(client.RequestedIds);
    }

    [Fact]
    public async Task ExecuteAsync_WithoutBudget_ProcessesEveryItem()
    {
        var client = new FakeFilmAffinityClient
        {
            CountRequestsAsNetwork = true,
            SearchResolver = _ => []
        };
        var config = new PluginConfiguration { ScheduledTaskMaxRequestsPerRun = 0 };
        var task = new TestableTask(client, config);
        task.ItemsToRefresh.AddRange(
        [
            new Movie { Name = "Pelicula uno", ProductionYear = 2001 },
            new Movie { Name = "Pelicula dos", ProductionYear = 2002 },
            new Movie { Name = "Pelicula tres", ProductionYear = 2003 }
        ]);

        await task.ExecuteAsync(new RecordingProgress(), CancellationToken.None);

        Assert.Equal(3, client.RequestedQueries.Count);
    }

    [Fact]
    public void GetDefaultTriggers_ReturnsDailyIntervalUsingEnumType()
    {
        var task = new TestableTask(new FakeFilmAffinityClient(), new PluginConfiguration());

        var trigger = Assert.Single(task.GetDefaultTriggers());

        // En Jellyfin 12.x el tipo del trigger es un enum (TaskTriggerInfoType).
        Assert.Equal(MediaBrowser.Model.Tasks.TaskTriggerInfoType.IntervalTrigger, trigger.Type);
        Assert.Equal(TimeSpan.FromDays(1).Ticks, trigger.IntervalTicks);
    }

    private sealed class TestableTask : RefreshFilmAffinityRatingsTask
    {
        public TestableTask(FakeFilmAffinityClient client, PluginConfiguration configuration)
            : base(
                null!,
                client,
                new FilmAffinityMatcher(),
                NullLogger<RefreshFilmAffinityRatingsTask>.Instance,
                () => configuration)
        {
        }

        public List<BaseItem> UpdatedItems { get; } = [];

        public List<BaseItem> ItemsToRefresh { get; } = [];

        protected override IReadOnlyList<BaseItem> GetItemsToRefresh(PluginConfiguration config)
            => ItemsToRefresh;

        protected override Task UpdateItemAsync(BaseItem item, CancellationToken cancellationToken)
        {
            UpdatedItems.Add(item);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingProgress : IProgress<double>
    {
        public List<double> Values { get; } = [];

        public void Report(double value) => Values.Add(value);
    }

    private static FilmAffinityFilmDetails Details(string id, float rating, int votes)
        => new()
        {
            FilmAffinityId = id,
            Rating = rating,
            VoteCount = votes,
            Title = "El padrino",
            Year = 1972
        };
}
