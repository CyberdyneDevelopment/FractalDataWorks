using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Caching;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>FDW-9956: whether a host keeps empty configuration reads is what the setting states, else what the host declares.</summary>
public sealed class EmptyReadKeepingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    public async Task WhatTheHostDeclaresAppliesWhenTheSettingStatesNothing(bool declared)
    {
        var read = await EmptyReadKeeping.Read(Settings(StatedSetting<bool>.Nothing), declared, TestContext.Current.CancellationToken);

        read.ShouldHaveSucceeded().ShouldBe(declared);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    public async Task AStatedValueWinsOverWhatTheHostDeclares(bool stated)
    {
        var read = await EmptyReadKeeping.Read(Settings(StatedSetting<bool>.Of(stated)), !stated, TestContext.Current.CancellationToken);

        read.ShouldHaveSucceeded().ShouldBe(stated);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASettingThatTurnsKeepingOffEmptiesTheCacheOnceRead()
    {
        var invalidator = new Mock<ICacheInvalidator>();
        var keeping = new EmptyReadKeeping(
            declared: true, _ => Task.FromResult<Result<bool>>(Result<bool>.Succeeded(false)), invalidator.Object);
        keeping.Keeps.ShouldBeTrue();

        await keeping.StartAsync(TestContext.Current.CancellationToken);

        keeping.Keeps.ShouldBeFalse();
        invalidator.Verify(cache => cache.InvalidateAll(), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASettingThatCannotBeReadStopsTheHost()
    {
        var keeping = new EmptyReadKeeping(
            declared: true, _ => Task.FromResult<Result<bool>>(Failure.From(CacheChangeLog<EmptyReadKeepingTests>.ReadFailed(NullLogger<EmptyReadKeepingTests>.Instance, "the store is away"))), invalidator: null);

        await Should.ThrowAsync<InvalidOperationException>(() => keeping.StartAsync(TestContext.Current.CancellationToken));
    }

    private static IEffectiveSettingsProvider Settings(StatedSetting<bool> stated)
    {
        var settings = new Mock<IEffectiveSettingsProvider>();
        settings
            .Setup(provider => provider.Read<bool>(SettingDefinitions.KeepEmptyConfigurationReads, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<bool>>.Succeeded(stated));
        return settings.Object;
    }
}
