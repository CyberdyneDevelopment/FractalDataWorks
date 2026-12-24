using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints;
using Fdw.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-7144: the create of a role or tenant setting override reads the overrides to see whether one is there. A read that failed (a cancel, a store that is down) is the
/// read's own failure, passed up whole, and is never "no such override": the create would go ahead and write a second row beside the one it could not see, or over a locked one.
/// </summary>
public sealed class CreateSettingFailedReadTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private sealed class RoleProbe(IRoleSettingConfigurationProvider provider)
        : CreateRoleSettingEndpointBase(NullLogger<CreateRoleSettingEndpointBase>.Instance, provider)
    {
        public Task<IGenericResult<bool>> Exists(CancellationToken ct) =>
            CheckExists(new CreateRoleSettingRequest { TenantId = Tenant, RoleName = "Admin", SettingName = "Theme" }, ct);
    }

    private sealed class TenantProbe(ITenantSettingConfigurationProvider provider)
        : CreateTenantSettingEndpointBase(NullLogger<CreateTenantSettingEndpointBase>.Instance, provider)
    {
        public Task<IGenericResult<bool>> Exists(CancellationToken ct) =>
            CheckExists(new CreateTenantSettingRequest { TenantId = Tenant, SettingName = "Theme" }, ct);
    }

    private static IGenericResult<IReadOnlyList<T>> Failed<T>() => GenericResult<IReadOnlyList<T>>.Failure(new GenericMessage("the store is down"));

    // On internal a cancelled read is a failure carrying the data gateway's cancel message (ConnectionLimitLog.OperationCancelled, DataGatewayService.cs:240).
    private const string CancelCode = "ABSTRACTIONS6-90001";

    private static IGenericResult<IReadOnlyList<T>> Cancelled<T>() =>
        GenericResult<IReadOnlyList<T>>.Failure(new GenericMessage(MessageSeverity.Debug, "the read was cancelled", CancelCode));

    private static IGenericResult<IReadOnlyList<T>> Held<T>(params T[] rows) => GenericResult<IReadOnlyList<T>>.Success(rows);

    private static RoleProbe Roles(IGenericResult<IReadOnlyList<IRoleSettingImplementationConfiguration>> read)
    {
        var provider = new Mock<IRoleSettingConfigurationProvider>(MockBehavior.Strict);
        provider.HoldsRows(() => read);
        return new RoleProbe(provider.Object);
    }

    private static TenantProbe Tenants(IGenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>> read)
    {
        var provider = new Mock<ITenantSettingConfigurationProvider>(MockBehavior.Strict);
        provider.HoldsRows(() => read);
        return new TenantProbe(provider.Object);
    }

    [Fact]
    public async Task ARoleSettingListThatCannotBeReadIsPassedUpAndTheCreateDoesNotGoAhead()
    {
        var exists = await Roles(Failed<IRoleSettingImplementationConfiguration>()).Exists(TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ATenantSettingListThatCannotBeReadIsPassedUpAndTheCreateDoesNotGoAhead()
    {
        var exists = await Tenants(Failed<ITenantSettingImplementationConfiguration>()).Exists(TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    // Release-Supervisor, DR-12776: a cancelled read is passed up with the cancel's own code; the create stops there.
    [Fact]
    public async Task ARoleSettingListReadThatWasCancelledIsPassedUpWithTheCancelsOwnCode()
    {
        var exists = await Roles(Cancelled<IRoleSettingImplementationConfiguration>()).Exists(TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.Messages[^1].Code.ShouldBe(CancelCode);
    }

    [Fact]
    public async Task ATenantSettingListReadThatWasCancelledIsPassedUpWithTheCancelsOwnCode()
    {
        var exists = await Tenants(Cancelled<ITenantSettingImplementationConfiguration>()).Exists(TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.Messages[^1].Code.ShouldBe(CancelCode);
    }

    [Fact]
    public async Task ARoleSettingNoOverrideHoldsIsFree()
    {
        var exists = await Roles(Held<IRoleSettingImplementationConfiguration>()).Exists(TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeFalse();
    }

    [Fact]
    public async Task ARoleSettingAnOverrideHoldsIsTaken()
    {
        var row = new RoleSettingImplementationConfiguration { TenantId = Tenant, RoleName = "admin", SettingName = "theme" };

        var exists = await Roles(Held<IRoleSettingImplementationConfiguration>(row)).Exists(TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeTrue();
    }

    [Fact]
    public async Task ATenantSettingAnOverrideHoldsIsTaken()
    {
        var row = new TenantSettingImplementationConfiguration { TenantId = Tenant, SettingName = "theme" };

        var exists = await Tenants(Held<ITenantSettingImplementationConfiguration>(row)).Exists(TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeTrue();
    }
}
