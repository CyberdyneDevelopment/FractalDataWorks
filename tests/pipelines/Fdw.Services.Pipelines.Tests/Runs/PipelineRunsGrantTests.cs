using Fdw.Services.Abstractions;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Pipelines.TestDouble;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Runs;

/// <summary>
/// A start that names a stored grant (FDW-6144): with no signed-in caller and no schedule, the run acts as the person the grant names once the grant is judged. The grant is the
/// one source of the person: a caller or a named person that is someone else, a second source, a refused grant and a host that cannot judge one are each refused.
/// </summary>
public sealed class PipelineRunsGrantTests
{
    private static readonly Guid Person = Guid.Parse("66666666-0000-0000-0000-000000000006");
    private static readonly Guid Other = Guid.Parse("77777777-0000-0000-0000-000000000007");
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Execution = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid Grant = Guid.Parse("99999999-0000-0000-0000-000000000009");

    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IPipelineRunner> _queued = new();
    private readonly Mock<IPipelineImplementationConfiguration> _pipeline = new();
    private readonly Mock<IAuthenticationContextAccessor> _accessor = new();
    private readonly Mock<IGrantedRunPerson> _judge = new();
    private PipelineStart? _handed;
    private GrantedRunStart? _judged;

    public PipelineRunsGrantTests()
    {
        _pipeline.SetupGet(p => p.Id).Returns(Guid.NewGuid());
        _pipeline.SetupGet(p => p.Name).Returns("ChatTurn");
        _pipeline.SetupGet(p => p.Implementation).Returns("Graph");
        _pipelines.Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(_pipeline.Object));
        _queued.SetupGet(r => r.RunMode).Returns(PipelineRunModes.ByName("Queued"));
        _queued
            .Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineStart, IPipelineImplementationConfiguration, CancellationToken>((start, _, _) => _handed = start)
            .ReturnsAsync(GenericResult<Guid>.Success(Execution));
        _judge.Setup(j => j.Judge(It.IsAny<GrantedRunStart>(), It.IsAny<CancellationToken>()))
            .Callback<GrantedRunStart, CancellationToken>((start, _) => _judged = start)
            .ReturnsAsync(GenericResult<Guid>.Success(Person));
        _accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext(Tenant));
    }

    private PipelineRuns Sut(IGrantedRunPerson? judge) => new(
        _pipelines.Object, [_queued.Object], Mock.Of<IExecutionRunControl>(), Mock.Of<IExecutionTracker>(), _accessor.Object,
        NullLogger<PipelineRuns>.Instance, judge);

    private PipelineRuns Sut() => Sut(_judge.Object);

    private static PipelineStart Start(Guid? person = null) => new()
    {
        PipelineName = "ChatTurn",
        TriggerSource = "HostStart",
        TenantId = Tenant,
        RunRoles = ["chat-runner"],
        Parameters = [],
        AwaitCompletion = false,
        PersonId = person,
        RunGrantId = Grant
    };

    private static ClaimsPrincipalAuthenticationContext PersonCaller(Guid person) => new ClaimsPrincipalAuthenticationContext(new ClaimsPrincipal(
        new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, person.ToString()), new Claim(ClaimDefinitions.tenantId.Name, Tenant.ToString())], "Test")));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartWithNoSignedInCallerThatNamesAGrantActsAsTheGrantsPerson()
    {
        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _handed.ShouldNotBeNull().PersonId.ShouldBe(Person);
        var judged = _judged.ShouldNotBeNull();
        judged.GrantId.ShouldBe(Grant);
        judged.PipelineName.ShouldBe("ChatTurn");
        judged.TenantId.ShouldBe(Tenant);
        judged.RunRoles.ShouldBe(["chat-runner"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartThatNamesTheGrantsPersonIsTaken()
    {
        var result = await Sut().Start(Start(Person), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _handed.ShouldNotBeNull().PersonId.ShouldBe(Person);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantsPersonCanStartTheirOwnRunUnderTheirGrant()
    {
        _accessor.SetupGet(a => a.Current).Returns(PersonCaller(Person));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _handed.ShouldNotBeNull().PersonId.ShouldBe(Person);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASignedInCallerCannotStartARunUnderAnotherPersonsGrant()
    {
        _accessor.SetupGet(a => a.Current).Returns(PersonCaller(Other));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-100830");
        _handed.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartThatNamesAnotherPersonThanTheGrantsIsRefused()
    {
        var result = await Sut().Start(Start(Other), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-100830");
        _handed.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantTheJudgeRefusesRefusesTheStartWithTheJudgesCode()
    {
        _judge.Setup(j => j.Judge(It.IsAny<GrantedRunStart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<Guid>.Failure(new GenericMessage("the grant has ended") { Code = "GRANTEDRUN-100869" }));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("GRANTEDRUN-100869");
        _handed.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AHostThatCannotJudgeAGrantRefusesTheStartAndNeverRunsAsNobody()
    {
        var result = await Sut(null).Start(Start(), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-60856");
        _handed.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartThatNamesAGrantAndAnotherSourceOfItsPersonIsRefused()
    {
        var released = await Sut().Start(
            Start(Person) with { Opened = new PipelineStartOpened(Execution, null) { ReleasesHeldRun = true } }, TestContext.Current.CancellationToken);
        var scheduled = await Sut().Start(
            Start(Person) with { Opened = new PipelineStartOpened(Execution, null) { ActsAsGrantedPerson = true } }, TestContext.Current.CancellationToken);

        released.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-20834");
        scheduled.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUNS-20834");
        _handed.ShouldBeNull();
        _judge.Verify(j => j.Judge(It.IsAny<GrantedRunStart>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartOfATypeThatRunsForAPersonIsTakenWhenItsGrantNamesOne()
    {
        _pipeline.SetupGet(p => p.Implementation).Returns(PersonOnlyPipelineType.OptionName);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _handed.ShouldNotBeNull().PersonId.ShouldBe(Person);
    }
}
