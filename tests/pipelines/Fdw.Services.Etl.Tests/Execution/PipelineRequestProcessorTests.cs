using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for <see cref="PipelineRequestProcessor.EstablishSystemAuthenticationContext"/> —
/// the seam that stamps a background execution's per-run DI scope with an authentication context,
/// so connections created within that scope resolve a SESSION_CONTEXT rather than the
/// deny-everywhere principal. Elevated rather than tenant-scoped by decision (FDW-767).
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class PipelineRequestProcessorTests
{
    private static PipelineRequestProcessor CreateSut() =>
        new(Mock.Of<IPipelineRunRequestStore>(), Mock.Of<IServiceScopeFactory>(), new StatedPipelineRuns(), NullLogger<PipelineRequestProcessor>.Instance);

    private static PipelineExecutionRequest CreateRequest(Guid? tenantId) => new()
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Guid.NewGuid(),
        PipelineName = "TestPipeline",
        TriggerSource = "Test",
        RunRoles = ["DataWriter"],
        TenantId = tenantId
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ScopeIsElevatedToTheSystemContext()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        var provider = services.BuildServiceProvider();
        var request = CreateRequest(Guid.NewGuid());
        var sut = CreateSut();

        // Act
        sut.EstablishSystemAuthenticationContext(provider, request);

        // Assert
        var accessor = provider.GetRequiredService<IAuthenticationContextAccessor>();
        accessor.Current.ShouldNotBeNull();
        accessor.Current!.IsSystemContext.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void ElevatesEvenWhenRequestHasNoTenantId()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        var provider = services.BuildServiceProvider();
        var request = CreateRequest(tenantId: null);
        var sut = CreateSut();

        // Act
        sut.EstablishSystemAuthenticationContext(provider, request);

        // Assert — a tenant-less execution must NOT be left on the deny principal: system
        // elevation does not consult TenantId, so its absence is not a reason to skip elevating.
        var accessor = provider.GetRequiredService<IAuthenticationContextAccessor>();
        accessor.Current.ShouldNotBeNull();
        accessor.Current!.IsSystemContext.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void DoesNotOverwriteAnAlreadyEstablishedContext()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        var provider = services.BuildServiceProvider();
        var accessor = provider.GetRequiredService<IAuthenticationContextAccessor>();
        var existingTenantId = Guid.NewGuid();
        var existing = new SystemAuthenticationContext(existingTenantId);
        accessor.Current = existing;
        var request = CreateRequest(Guid.NewGuid());
        var sut = CreateSut();

        // Act
        sut.EstablishSystemAuthenticationContext(provider, request);

        // Assert
        accessor.Current.ShouldBeSameAs(existing);
        accessor.Current!.ActiveTenantId.ShouldBe(existingTenantId);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Security")]
    public void DoesNotThrowWhenAccessorIsNotRegistered()
    {
        // Arrange
        var services = new ServiceCollection();
        var provider = services.BuildServiceProvider();
        var request = CreateRequest(Guid.NewGuid());
        var sut = CreateSut();

        // Act / Assert — no accessor registered (Connections.MsSql not loaded) must be a safe no-op.
        Should.NotThrow(() => sut.EstablishSystemAuthenticationContext(provider, request));
    }

    private static PipelineExecutionRequest RequestWithCap(int? rowsPerSource) => new()
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Guid.NewGuid(),
        PipelineName = "TestPipeline",
        TriggerSource = "Test",
        RunRoles = ["DataWriter"],
        TestRowsPerSource = rowsPerSource
    };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequestWithARowCapRunsAsATestRunThatWritesNothing()
    {
        var options = PipelineRequestProcessor.OptionsOf(RequestWithCap(5));

        options.IsTestMode.ShouldBeTrue();
        options.MaxRowsPerSource.ShouldBe(5);
        options.SkipDestinationWrites.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequestWithoutARowCapRunsForReal()
    {
        var options = PipelineRequestProcessor.OptionsOf(RequestWithCap(null));

        options.IsTestMode.ShouldBeFalse();
        options.SkipDestinationWrites.ShouldBe(PipelineExecutionOptions.Production.SkipDestinationWrites);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Etl")]
    public void TestRunKeepsTheTenantExecutionAndRolesOfTheRequest()
    {
        var request = RequestWithCap(3);

        var options = PipelineRequestProcessor.OptionsOf(request);

        options.ExecutionId.ShouldBe(request.ExecutionId);
        options.RunRoles.ShouldBe(request.RunRoles);
    }

    // FDW-7829: a cancelled result inside a run (its identity, its execution) ends the run the way the run's catches expect a cancel: an
    // OperationCanceledException on the run's own token when a person cancelled it, on the host's stop token otherwise.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ACancelledResultEndsARunAPersonCancelledOnTheRunsOwnToken()
    {
        using var run = new PipelineRunHandle(Guid.NewGuid(), new ConcurrentDictionary<Guid, PipelineRunHandle>(), CancellationToken.None);
        run.Cancel();

        var thrown = Should.Throw<OperationCanceledException>(() =>
            PipelineRequestProcessor.ThrowIfCancelled(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult(), run, CancellationToken.None));

        thrown.CancellationToken.ShouldBe(run.Token);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ACancelledResultEndsARunNoPersonCancelledOnTheHostsStopToken()
    {
        using var stopping = new CancellationTokenSource();
        using var run = new PipelineRunHandle(Guid.NewGuid(), new ConcurrentDictionary<Guid, PipelineRunHandle>(), CancellationToken.None);

        var thrown = Should.Throw<OperationCanceledException>(() =>
            PipelineRequestProcessor.ThrowIfCancelled(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult(), run, stopping.Token));

        thrown.CancellationToken.ShouldBe(stopping.Token);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ASuccessOrAFailureIsNotACancelAndDoesNotEndTheRun()
    {
        using var run = new PipelineRunHandle(Guid.NewGuid(), new ConcurrentDictionary<Guid, PipelineRunHandle>(), CancellationToken.None);

        Should.NotThrow(() => PipelineRequestProcessor.ThrowIfCancelled(Result.Succeeded(), run, CancellationToken.None));
        Should.NotThrow(() => PipelineRequestProcessor.ThrowIfCancelled(Failure.From(new GenericMessage("refused")), run, CancellationToken.None));
    }

    // FDW-7829: the owning organization's read answers the read's cancel as a cancel (its callers end the run on it); a failed read is logged and
    // answers no owner, as before.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ACancelledReadOfTheOwningOrgIsPassedUpAsACancel()
    {
        var owner = await CreateSut().ResolveOwningOrg(
            PipelinesAnswering(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IPipelineImplementationConfiguration>()),
            CreateRequest(Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        owner.HasSucceeded(out _).ShouldBeFalse();
        owner.IsFailure.ShouldBeFalse();
        owner.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AFailedReadOfTheOwningOrgAnswersNoOwnerAsBefore()
    {
        var owner = await CreateSut().ResolveOwningOrg(
            PipelinesAnswering(Failure.From(new GenericMessage("not read"))),
            CreateRequest(Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        owner.HasSucceeded(out var ownerValue).ShouldBeTrue();
        ownerValue.ShouldBeNull();
    }

    private static ServiceProvider PipelinesAnswering(Result<IPipelineImplementationConfiguration> read)
    {
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines
            .Setup(p => p.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(read);
        var services = new ServiceCollection();
        services.AddSingleton(pipelines.Object);
        return services.BuildServiceProvider();
    }
}
