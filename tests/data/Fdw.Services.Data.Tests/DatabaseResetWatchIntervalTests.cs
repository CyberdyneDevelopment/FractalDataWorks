using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// How often a host looks at its configuration databases for a reset is the setting ResetWatchIntervalSeconds (FDW-3207): the watcher is
/// built from it and from nothing else, and a host that has settings and no positive value does not start.
/// </summary>
public sealed class DatabaseResetWatchIntervalTests
{
    private sealed class NoSources : IDatabaseGenerationCatalog
    {
        public IReadOnlyList<IDatabaseGenerationSource> Sources() => [];
    }

    private sealed class EmptyInvalidator : ICacheInvalidator
    {
        public void InvalidateByTag(string tag)
        {
        }

        public void InvalidateByTags(IEnumerable<string> tags)
        {
        }

        public void InvalidateAll()
        {
        }
    }

    private static Mock<IEffectiveSettingsProvider> Settings(int seconds)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.ResetWatchIntervalSeconds, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(seconds)));
        return settings;
    }

    private static IServiceCollection Host(bool withCache)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton<IDatabaseGenerationCatalog>(new NoSources())
            .AddSingleton(accessor.Object);
        return withCache ? services.AddSingleton<ICacheInvalidator>(new EmptyInvalidator()) : services;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task TheIntervalIsTheSettingInSeconds()
    {
        var read = await DatabaseResetWatchInterval.Read(Settings(30).Object, NullLogger<DatabaseResetWatchIntervalTests>.Instance, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue();
        readValue.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task AnIntervalThatIsNotPositiveFailsNamingTheSetting(int seconds)
    {
        var read = await DatabaseResetWatchInterval.Read(Settings(seconds).Object, NullLogger<DatabaseResetWatchIntervalTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        string.Concat(read.CurrentMessage).ShouldContain("ResetWatchIntervalSeconds");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task TheWatcherAHostStartsWithLooksAtTheIntervalTheSettingGives()
    {
        using var services = Host(withCache: true).AddSingleton(Settings(45).Object).BuildServiceProvider();
        using var watcher = DatabaseResetWatcher.Create(services);

        await watcher.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            watcher.Interval.ShouldBe(TimeSpan.FromSeconds(45));
        }
        finally
        {
            await watcher.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AHostWhoseSettingIsNotPositiveDoesNotStartTheWatcherAndNamesTheSetting()
    {
        using var services = Host(withCache: true).AddSingleton(Settings(0).Object).BuildServiceProvider();
        using var watcher = DatabaseResetWatcher.Create(services);

        var failure = await Should.ThrowAsync<InvalidOperationException>(() => watcher.StartAsync(TestContext.Current.CancellationToken));

        failure.Message.ShouldContain("ResetWatchIntervalSeconds");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AHostThatRegistersNoSettingsWatchesNothingAndAssumesNoInterval()
    {
        using var services = Host(withCache: true).BuildServiceProvider();

        DatabaseResetWatcher.Create(services).Interval.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void AHostThatKeepsNoCacheWatchesNothingAndDoesNotReadTheSetting()
    {
        var settings = Settings(0);
        using var services = Host(withCache: false).AddSingleton(settings.Object).BuildServiceProvider();

        DatabaseResetWatcher.Create(services).Interval.ShouldBeNull();
        settings.Verify(s => s.Read<int>(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
