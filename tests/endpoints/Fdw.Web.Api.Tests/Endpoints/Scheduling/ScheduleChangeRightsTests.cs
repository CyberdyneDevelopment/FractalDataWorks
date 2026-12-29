using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Scheduling;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Fdw.Services.Scheduling.Endpoints;
using Fdw.Tests.Shared;
using FastEndpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Scheduling;

/// <summary>
/// A change of a schedule never uses rights that the person who makes it does not have (FDW-11056): what the schedule runs is changed by the grant's person, or by
/// somebody who states rights they hold.
/// </summary>
[Trait("Category", "Security")]
public sealed class ScheduleChangeRightsTests
{
    private const string Kind = "Cron";
    private const string Name = "Nightly";
    private const string HeldRole = "etl-runner";
    private const string OtherRole = "finance-runner";
    private const string AnotherPerson = "ENDPOINTS10-101006";
    private const string RolesNotHeld = "ENDPOINTS10-101007";

    private static readonly Guid Tenant = Guid.Parse("11056000-0000-0000-0000-0000000000a1");
    private static readonly Guid Schedule = Guid.Parse("11056000-0000-0000-0000-000000000001");
    private static readonly Guid Pipeline = Guid.Parse("11056000-0000-0000-0000-0000000000b1");
    private static readonly Guid OtherPipeline = Guid.Parse("11056000-0000-0000-0000-0000000000b2");
    private static readonly Guid GrantId = Guid.Parse("11056000-0000-0000-0000-0000000000c1");
    private static readonly Guid NewGrantId = Guid.Parse("11056000-0000-0000-0000-0000000000c2");
    private static readonly Guid PersonA = Guid.Parse("11056000-0000-0000-0000-0000000000d1");
    private static readonly Guid PersonB = Guid.Parse("11056000-0000-0000-0000-0000000000d2");
    private static readonly DateTimeOffset Ends = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Mock<IRunGrants> _grants = new();
    private readonly Mock<IRoleGrants> _roleGrants = new();
    private readonly List<IScheduleImplementationConfiguration> _saved = [];

    internal IReadOnlyList<IScheduleImplementationConfiguration> Saved => _saved;

    public ScheduleChangeRightsTests()
    {
        _roleGrants.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(["pipelines:execute"]));
        _grants.Setup(g => g.Read(GrantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<RunGrant>.Success(new RunGrant { Id = GrantId, PersonId = PersonA, ExpiresAt = Ends, Permissions = ["pipelines:execute"] }));
        _grants.Setup(g => g.Issue(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<RunGrant>.Success(new RunGrant { Id = NewGrantId, PersonId = PersonB, ExpiresAt = Ends, Permissions = ["pipelines:execute"] }));
        _grants.Setup(g => g.Revoke(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonWhoSelectsAnotherPipelineDoesNotKeepTheGrant()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest { PipelineId = OtherPipeline, PipelineName = "Ledger" });

        Refused(updated, AnotherPerson);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonWhoChangesTheParametersDoesNotKeepTheGrant()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest { Parameters = [Parameter("Region", "West")] });

        Refused(updated, AnotherPerson);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonWhoChangesTheRunRolesDoesNotKeepTheGrant()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest { RunRoles = [HeldRole] }, HeldRole);

        Refused(updated, AnotherPerson);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGrantThatCannotBeReadRefusesTheChange()
    {
        _grants.Setup(g => g.Read(GrantId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<RunGrant>.Failure(new GenericMessage("the grant store did not answer")));

        var updated = await Update(Stored(GrantId), PersonA, new UpdateScheduleRequest { PipelineId = OtherPipeline, PipelineName = "Ledger" });

        updated.IsFailure.ShouldBeTrue();
        updated.CurrentMessage.ShouldNotBeNull().ShouldContain("the grant store did not answer");
        _saved.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APipelineIsNotSelectedForRunRolesTheCallerDoesNotHold()
    {
        var updated = await Update(Stored(grant: null), PersonB, new UpdateScheduleRequest { PipelineId = OtherPipeline, PipelineName = "Ledger" }, HeldRole);

        Refused(updated, RolesNotHeld);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ParametersAreNotChangedForRunRolesTheCallerDoesNotHold()
    {
        var updated = await Update(Stored(grant: null), PersonB, new UpdateScheduleRequest { Parameters = [Parameter("Region", "West")] }, HeldRole);

        Refused(updated, RolesNotHeld);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGrantIsNotRemovedOntoRunRolesTheCallerDoesNotHold()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest { RunAs = new ScheduleRunAsRequest { Remove = true } }, HeldRole);

        Refused(updated, RolesNotHeld);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonStillChangesWhenTheScheduleRunsAndSwitchesItOff()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest { CronExpression = "0 0 4 * * ?", IsEnabled = false });

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().RunGrantId.ShouldBe(GrantId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnUpdateThatSendsTheStoredValuesBackPasses()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest
        {
            PipelineId = Pipeline,
            PipelineName = "Orders",
            Parameters = [Parameter("Region", "East")],
            RunRoles = [OtherRole],
            CronExpression = "0 0 2 * * ?",
        });

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().RunGrantId.ShouldBe(GrantId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePersonWhoGaveTheGrantStillChangesEverythingItRuns()
    {
        var updated = await Update(Stored(GrantId), PersonA, new UpdateScheduleRequest
        {
            PipelineId = OtherPipeline,
            PipelineName = "Ledger",
            Parameters = [Parameter("Region", "West")],
        });

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().RunGrantId.ShouldBe(GrantId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoHoldsTheStoredRunRolesSelectsAnotherPipeline()
    {
        var updated = await Update(Stored(grant: null), PersonB, new UpdateScheduleRequest { PipelineId = OtherPipeline, PipelineName = "Ledger" }, OtherRole);

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().PipelineId.ShouldBe(OtherPipeline);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonRemovesTheGrantAndStatesRunRolesTheyHold()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest
        {
            PipelineId = OtherPipeline,
            PipelineName = "Ledger",
            RunRoles = [HeldRole],
            RunAs = new ScheduleRunAsRequest { Remove = true },
        }, HeldRole);

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().RunGrantId.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnotherPersonStatesTheirOwnRunAs()
    {
        var updated = await Update(Stored(GrantId), PersonB, new UpdateScheduleRequest
        {
            PipelineId = OtherPipeline,
            PipelineName = "Ledger",
            RunAs = new ScheduleRunAsRequest { Permissions = ["pipelines:execute"], ExpiresAt = Ends },
        });

        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _saved.ShouldHaveSingleItem().RunGrantId.ShouldBe(NewGrantId);
    }

    internal static PipelineParameterValue Parameter(string name, string value) => new() { Name = name, Value = value };

    // The schedule as it is stored: person A's, running Orders for the region East with a run role that only some people hold.
    internal static ScheduleImplementationConfiguration Stored(Guid? grant)
    {
        var stored = new ScheduleImplementationConfiguration
        {
            Id = Schedule,
            Name = Name,
            Domain = "Schedule",
            Implementation = Kind,
            PipelineId = Pipeline,
            PipelineName = "Orders",
            CronExpression = "0 0 2 * * ?",
            TimeZoneId = "Etc/UTC",
            MissedFireRule = "Skip",
            RunGrantId = grant,
            Parameters = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["Region"] = "East" },
        };
        stored.ReplaceRunRoles([OtherRole]);
        return stored;
    }

    private void Refused(IGenericResult result, string code)
    {
        _saved.Select(saved => saved.RunGrantId).ShouldBeEmpty("the update was saved, with these grants");
        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(code);
        _grants.Verify(g => g.Issue(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    internal async Task<IGenericResult<ScheduleDetailDto>> Update(
        ScheduleImplementationConfiguration stored, Guid person, UpdateScheduleRequest request, params string[] roles)
    {
        request.Name = Name;
        var caller = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimDefinitions.sub.Name, person.ToString()),
                new Claim(ClaimDefinitions.tenantId.Name, Tenant.ToString()),
                new Claim(ClaimDefinitions.perm.Name, "schedules:run-as-me"),
                new Claim(ClaimDefinitions.perm.Name, "pipelines:execute"),
                .. roles.Select(role => new Claim(ClaimDefinitions.roles.Name, role)),
            ],
            "Test"));
        var endpoint = Factory.Create<Endpoint>(context => context.User = caller, Schedules(stored), _roleGrants.Object, _grants.Object);

        return await endpoint.Run(request, TestContext.Current.CancellationToken);
    }

    // The real provider over one stored schedule; what is saved is recorded.
    private ScheduleConfigurationProvider Schedules(ScheduleImplementationConfiguration stored)
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(
            Tenant, "Schedule", (new DomainConfiguration { Id = Schedule, Name = Name, Domain = "Schedule", Implementation = Kind }, Tenant));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IScheduleImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(ScheduleImplementationConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IScheduleImplementationConfiguration>.Success(Copy(stored)));
        implementation.Setup(p => p.Save(
                It.IsAny<IScheduleImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IScheduleImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _saved.Add(record))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));

        var provider = new ScheduleConfigurationProvider(
            NullLogger<ScheduleConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "Schedule", writer.Object, queries.Object);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }

    // Each read answers a record of its own, as a store does: the update changes the record it read.
    private static ScheduleImplementationConfiguration Copy(ScheduleImplementationConfiguration stored)
    {
        var copy = Stored(stored.RunGrantId);
        copy.Description = stored.Description;
        return copy;
    }

    /// <summary>The update as a host closes it, with its protected step opened to the test.</summary>
    public sealed class Endpoint(ScheduleConfigurationProvider provider, IRoleGrants grants, IRunGrants runGrants)
        : UpdateScheduleEndpointBase<IScheduleImplementationConfiguration>(
            NullLogger<UpdateScheduleEndpointBase<IScheduleImplementationConfiguration>>.Instance, provider, grants, runGrants)
    {
        /// <summary>Runs the update.</summary>
        public Task<IGenericResult<ScheduleDetailDto>> Run(UpdateScheduleRequest request, CancellationToken cancellationToken)
            => Update(request, ScheduleDtoMapper.Detail(Stored(grant: null)), cancellationToken);

        /// <inheritdoc />
        protected override ScheduleDetailDto MapExistingToDetail(IScheduleImplementationConfiguration config) => ScheduleDtoMapper.Detail(config);

        /// <inheritdoc />
        protected override IScheduleImplementationConfiguration MergeUpdate(
            UpdateScheduleRequest request, IScheduleImplementationConfiguration existing, IReadOnlyList<string>? runRoles)
            => UpdateScheduleChanges.Apply(request, existing, runRoles);

        /// <inheritdoc />
        protected override ScheduleDetailDto MapUpdatedToDetail(IScheduleImplementationConfiguration savedConfig, IScheduleImplementationConfiguration updatedConfig)
            => ScheduleDtoMapper.Detail(savedConfig);
    }
}
