using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Who a start that names a stored grant acts as (FDW-6144): the person the grant names, once the grant has not ended, it allows what the run's roles carry and the person may
/// still act, judged as a schedule's fire is. Each refusal has its own code.
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class GrantedRunPersonTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Person = Guid.Parse("66666666-0000-0000-0000-000000000006");
    private static readonly Guid Grant = Guid.Parse("99999999-0000-0000-0000-000000000009");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<IRunGrants> _grants = new();
    private readonly Mock<IRoleGrants> _roles = new();
    private readonly Mock<IUserPermissions> _permissions = new();
    private readonly Mock<IIssuanceEligibility> _eligibility = new();
    private readonly Mock<ITenantProvider> _tenants = new();
    private readonly Mock<ITenantAccess> _access = new();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    public GrantedRunPersonTests()
    {
        _roles.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded(["datasets:read", "pipelines:execute"]));
        _eligibility
            .Setup(e => e.MayBeIssued(It.IsAny<Principal>(), _access.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Decision>.Succeeded(new Decision { Permitted = true, Reason = "the account is active" }));
        _permissions.Setup(p => p.Get(Person.ToString(), Tenant, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<EffectiveAuthorization>.Succeeded(new EffectiveAuthorization(["datasets:read", "pipelines:execute"], ["Analyst"], null)));
        _tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IEnumerable<ITenant>>.Succeeded([]));
        GrantIs(new RunGrant { Id = Grant, PersonId = Person, ExpiresAt = Now.AddDays(1), Permissions = ["datasets:read", "pipelines:execute"] });
    }

    private void GrantIs(RunGrant grant) =>
        _grants.Setup(g => g.Read(Grant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<RunGrant>.Succeeded(grant));

    private GrantedRunPerson Sut()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_roles.Object);
        services.AddSingleton(_permissions.Object);
        services.AddSingleton(_eligibility.Object);
        services.AddSingleton(_tenants.Object);
        services.AddSingleton(_access.Object);
        return new GrantedRunPerson(_grants.Object, services.BuildServiceProvider(), new FixedClock(Now), NullLogger<GrantedRunPerson>.Instance);
    }

    private static GrantedRunStart Start() => new(Grant, "ChatTurn", Tenant, ["DataWriter"]);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartThatNamesAGrantActsAsThePersonTheGrantNames()
    {
        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.ShouldHaveSucceeded().ShouldBe(Person);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantThatHasEndedRefusesTheStartWithItsOwnCode()
    {
        GrantIs(new RunGrant { Id = Grant, PersonId = Person, ExpiresAt = Now, Permissions = ["datasets:read", "pipelines:execute"] });

        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("GRANTEDRUN-100869");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARevokedGrantRefusesTheStartWithTheSameCode()
    {
        GrantIs(new RunGrant { Id = Grant, PersonId = Person, ExpiresAt = Now.AddDays(1), Permissions = ["datasets:read", "pipelines:execute"], IsRevoked = true });

        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("GRANTEDRUN-100869");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("revoked");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantThatAllowsLessThanTheRunRolesCarryRefusesTheStart()
    {
        GrantIs(new RunGrant { Id = Grant, PersonId = Person, ExpiresAt = Now.AddDays(1), Permissions = ["datasets:read"] });

        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("GRANTEDRUN-100870");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("pipelines:execute");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWhoMayNoLongerActRefusesTheStartWithTheCodeARunThatStartsUses()
    {
        _eligibility
            .Setup(e => e.MayBeIssued(It.IsAny<Principal>(), _access.Object, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Decision>.Succeeded(new Decision { Permitted = false, Reason = "the account is disabled" }));

        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("RUNPERSON-100833");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AGrantThatCannotBeReadRefusesTheStartAndNeverRunsAsNobody()
    {
        _grants.Setup(g => g.Read(Grant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "STORE-71000")));

        var result = await Sut().Judge(Start(), TestContext.Current.CancellationToken);

        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("GRANTEDRUN-70868");
    }
}
