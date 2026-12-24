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
/// FDW-10484: the update of a tenant or role setting reads the one row it changes. A read that fails is the request's failure, never "no such setting", and saves nothing.
/// The mocks are strict: a read of the whole list, or a save that a test did not set up, throws.
/// </summary>
public sealed class UpdateSettingReadTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private sealed class RoleProbe(IRoleSettingConfigurationProvider provider)
        : UpdateRoleSettingEndpointBase(NullLogger<UpdateRoleSettingEndpointBase>.Instance, provider)
    {
        private static readonly UpdateRoleSettingRequest Request = new() { TenantId = Tenant, RoleName = "Admin", SettingName = "Theme", SettingValue = "dark" };

        public Task<IGenericResult<RoleSettingSummaryDto?>> Find(CancellationToken ct) => FindForUpdate(Request, ct);

        public Task<IGenericResult<RoleSettingSummaryDto>> Change(CancellationToken ct) => Update(Request, new RoleSettingSummaryDto { RoleName = "Admin", SettingName = "Theme", SettingValue = "light" }, ct);
    }

    private sealed class TenantProbe(ITenantSettingConfigurationProvider provider)
        : UpdateTenantSettingEndpointBase(NullLogger<UpdateTenantSettingEndpointBase>.Instance, provider)
    {
        private static readonly UpdateTenantSettingRequest Request = new() { TenantId = Tenant, SettingName = "Theme", SettingValue = "dark" };

        public Task<IGenericResult<TenantSettingSummaryDto?>> Find(CancellationToken ct) => FindForUpdate(Request, ct);

        public Task<IGenericResult<TenantSettingSummaryDto>> Change(CancellationToken ct) => Update(Request, new TenantSettingSummaryDto { SettingName = "Theme", SettingValue = "light" }, ct);
    }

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
    public async Task ATenantSettingThatCannotBeReadFailsTheUpdateWithTheReadsFailure()
    {
        var probe = Tenants(GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Failure(new GenericMessage("the store is down")));

        var found = await probe.Find(TestContext.Current.CancellationToken);
        var changed = await probe.Change(TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
        changed.IsFailure.ShouldBeTrue();
        changed.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ARoleSettingThatCannotBeReadFailsTheUpdateWithTheReadsFailure()
    {
        var probe = Roles(GenericResult<IReadOnlyList<IRoleSettingImplementationConfiguration>>.Failure(new GenericMessage("the store is down")));

        var found = await probe.Find(TestContext.Current.CancellationToken);
        var changed = await probe.Change(TestContext.Current.CancellationToken);

        found.IsFailure.ShouldBeTrue();
        found.CurrentMessage.ShouldBe("the store is down");
        changed.IsFailure.ShouldBeTrue();
        changed.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task ATenantSettingWithNoRowIsNotFound()
    {
        var found = await Tenants(GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success([])).Find(TestContext.Current.CancellationToken);

        found.IsSuccess.ShouldBeTrue();
        found.Value.ShouldBeNull();
    }

    [Fact]
    public async Task ARoleSettingWithNoRowIsNotFound()
    {
        var found = await Roles(GenericResult<IReadOnlyList<IRoleSettingImplementationConfiguration>>.Success([])).Find(TestContext.Current.CancellationToken);

        found.IsSuccess.ShouldBeTrue();
        found.Value.ShouldBeNull();
    }

    [Fact]
    public async Task ATenantSettingIsFoundByItsFields()
    {
        var row = new TenantSettingImplementationConfiguration { TenantId = Tenant, SettingName = "theme", SettingValue = "light" };

        var found = await Tenants(GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success([row])).Find(TestContext.Current.CancellationToken);

        found.Value!.SettingValue.ShouldBe("light");
    }

    [Fact]
    public async Task ARoleSettingIsFoundByItsFields()
    {
        var row = new RoleSettingImplementationConfiguration { TenantId = Tenant, RoleName = "admin", SettingName = "theme", SettingValue = "light" };

        var found = await Roles(GenericResult<IReadOnlyList<IRoleSettingImplementationConfiguration>>.Success([row])).Find(TestContext.Current.CancellationToken);

        found.Value!.SettingValue.ShouldBe("light");
    }
}
