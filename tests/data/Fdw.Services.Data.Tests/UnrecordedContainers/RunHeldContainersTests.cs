using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>
/// FDW-7988: the data store provider looks a container its recorded read did not find up only for the pipeline run whose work is running, holds what it found
/// for that run only, shares nothing between runs, and keeps nothing once the run ends. Outside a run, and for a read that broke, the recorded answer stands.
/// </summary>
public sealed class RunHeldContainersTests
{
    private readonly Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> _configuration = new();
    private readonly CountingLookup _lookup = new();
    private readonly IDataContainer _found = Mock.Of<IDataContainer>();

    public RunHeldContainersTests()
    {
        NotRecorded();
        _lookup.Answer = _ => Task.FromResult(GenericResult<IDataContainer>.Success(_found));
    }

    // The recorded read: no store answers the narrowed read, which the core provider says in the Missing category.
    private void NotRecorded()
        => _configuration
            .Setup(p => p.Get("Feeds", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(default!));

    private ConfigurationGatewayDataStoreProvider Build() => new(
        NullLogger<ConfigurationGatewayDataStoreProvider>.Instance,
        new ConfiguredDataStoreProvider(NullLogger<ConfiguredDataStoreProvider>.Instance, _configuration.Object, new Mock<IDataStoreBuilderSelector>().Object),
        _configuration.Object,
        null,
        new Lazy<IUnrecordedContainerLookup?>(() => _lookup));

    private static Task<IGenericResult<IDataContainer>> Ask(ConfigurationGatewayDataStoreProvider provider)
        => provider.Get("Feeds", "tmp", "orders", TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OutsideARunNothingIsLookedUp()
    {
        var answer = await Ask(Build());

        FailureCategory.IsMissing(answer).ShouldBeTrue();
        _lookup.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableARunNeedsTwiceIsLookedUpOnceForThatRun()
    {
        var provider = Build();
        var run = Guid.NewGuid();
        using (RunContainers.Open(run))
        {
            (await Ask(provider)).Value.ShouldBeSameAs(_found);
            (await Ask(provider)).Value.ShouldBeSameAs(_found);
        }

        _lookup.Calls.ShouldBe(1);
        _lookup.LastRun.ShouldBe(run);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task StepsThatAskAtOnceShareOneLookup()
    {
        var gate = new TaskCompletionSource<IGenericResult<IDataContainer>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _lookup.Answer = _ => gate.Task;
        var provider = Build();
        using (RunContainers.Open(Guid.NewGuid()))
        {
            var first = Ask(provider);
            var second = Ask(provider);
            gate.SetResult(GenericResult<IDataContainer>.Success(_found));
            (await first).Value.ShouldBeSameAs(_found);
            (await second).Value.ShouldBeSameAs(_found);
        }

        _lookup.Calls.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AStepIsNotCancelledByAnotherStepsTokenAndLooksForItselfWhenTheFirstLookupWasCancelled()
    {
        var gate = new TaskCompletionSource<IGenericResult<IDataContainer>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _lookup.Answer = token =>
        {
            token.Register(() => gate.TrySetCanceled(token));
            return gate.Task;
        };
        var provider = Build();
        using var first = new CancellationTokenSource();
        using (RunContainers.Open(Guid.NewGuid()))
        {
            var cancelled = provider.Get("Feeds", "tmp", "orders", first.Token);
            var second = Ask(provider);
            _lookup.Answer = _ => Task.FromResult(GenericResult<IDataContainer>.Success(_found));
            await first.CancelAsync();

            await Should.ThrowAsync<OperationCanceledException>(() => cancelled);
            (await second).Value.ShouldBeSameAs(_found);
        }

        _lookup.Calls.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoRunsDoNotShareWhatTheyLookedUp()
    {
        var provider = Build();
        using (RunContainers.Open(Guid.NewGuid()))
            await Ask(provider);
        using (RunContainers.Open(Guid.NewGuid()))
            await Ask(provider);

        _lookup.Calls.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task WhatARunHeldIsGoneWhenItsStepsEnd()
    {
        var provider = Build();
        var run = RunContainers.Open(Guid.NewGuid());
        await Ask(provider);
        run.Dispose();

        RunContainers.Current.ShouldBeNull();
        (await Ask(provider)).IsFailure.ShouldBeTrue();
        _lookup.Calls.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ALookupThatFoundNothingIsNotHeldSoTheNextStepLooksAgain()
    {
        _lookup.Answer = _ => Task.FromResult(GenericResult<IDataContainer>.Failure(new GenericMessage(MessageSeverity.Error, "not there", "UNRECORDED-31003")));
        var provider = Build();
        using (RunContainers.Open(Guid.NewGuid()))
        {
            (await Ask(provider)).IsFailure.ShouldBeTrue();
            _lookup.Answer = _ => Task.FromResult(GenericResult<IDataContainer>.Success(_found));
            (await Ask(provider)).Value.ShouldBeSameAs(_found);
        }

        _lookup.Calls.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ACancelledLookupIsPassedUpAndNotHeld()
    {
        _lookup.Answer = token => Task.FromCanceled<IGenericResult<IDataContainer>>(new CancellationToken(canceled: true));
        var provider = Build();
        using (RunContainers.Open(Guid.NewGuid()))
        {
            await Should.ThrowAsync<OperationCanceledException>(() => Ask(provider));
            _lookup.Answer = _ => Task.FromResult(GenericResult<IDataContainer>.Success(_found));
            (await Ask(provider)).Value.ShouldBeSameAs(_found);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ARecordedReadThatBrokeIsNotLookedUp()
    {
        _configuration
            .Setup(p => p.Get("Feeds", ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Failure(new GenericMessage("the configuration read broke")));
        using (RunContainers.Open(Guid.NewGuid()))
        {
            var answer = await Ask(Build());
            answer.CurrentMessage.ShouldNotBeNull().ShouldContain("the configuration read broke");
        }

        _lookup.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task WorkOutsideTheRunsStepsLooksNothingUp()
    {
        using (RunContainers.Open(Guid.NewGuid()))
        {
            using (RunContainers.Outside())
                FailureCategory.IsMissing(await Ask(Build())).ShouldBeTrue();

            RunContainers.Current.ShouldNotBeNull();
        }

        _lookup.Calls.ShouldBe(0);
    }
}
