using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Rights;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>FDW-11244: the save check judges from the store and not from the cache.</summary>
[Trait("Category", "Security")]
public sealed class RunContentSaveGateReadTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task EveryReadOfTheJudgmentIsUncached()
    {
        List<bool> uncached = [];
        var services = new ServiceCollection();
        services.AddSingleton(Holding(RunRightsHolderKinds.Schedule, uncached));
        services.AddSingleton(Holding(RunRightsHolderKinds.Webhook, uncached));
        await using var provider = services.BuildServiceProvider();
        var gate = new RunContentSaveGate(
            provider.GetRequiredService<IServiceScopeFactory>(), new AuthenticationContextAccessor(), TimeProvider.System);
        var written = new Mock<IImplementationConfiguration>();
        written.SetupGet(record => record.Name).Returns("Orders");

        var admitted = await gate.Admits(
            new RunContentChange(RunContentKinds.Pipeline, Guid.CreateVersion7(), null, written.Object), TestContext.Current.CancellationToken);

        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
        uncached.ShouldBe([true, true]);
        UncachedConfigurationReads.IsActive.ShouldBeFalse();
    }

    // A contributor with no holders, which records how it was asked to read.
    private static IRunRightsHolders Holding(string kind, List<bool> uncached)
    {
        var contributor = new Mock<IRunRightsHolders>();
        contributor.SetupGet(holders => holders.Kind).Returns(kind);
        contributor.Setup(holders => holders.Holders(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<RunRightsHolder>>.Succeeded([]))
            .Callback(() => uncached.Add(UncachedConfigurationReads.IsActive));
        return contributor.Object;
    }
}
