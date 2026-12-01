using System;
using System.Collections.Generic;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Settings.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-8232: a server setting is in force for the whole server, so the server setting provider admits its write only from a caller acting in the global
/// tenant or a system context working for no tenant. Every writer goes through the provider: PATCH /platform/settings, POST and PATCH /settings/server.
/// </summary>
public sealed class ServerSettingWriteGateTests
{
    private static readonly Guid NamedTenant = Guid.CreateVersion7();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    public async System.Threading.Tasks.Task AWriteByACallerActingInANamedTenantIsRefusedWithItsCodeAndNothingIsRead()
    {
        // The gateway is strict and set up for nothing: a refusal that reached the store would fail the test on the call itself.
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant));

        var saved = await provider.Save(Row(), "ServerSetting", "ServerSetting", "MaxRows", TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        saved.Messages[^1].Code.ShouldBe("SETTINGS-102950");
        saved.CurrentMessage.ShouldNotBeNull().ShouldContain(NamedTenant.ToString());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    public async System.Threading.Tasks.Task ARemovalByACallerActingInANamedTenantIsRefusedWithItsCode()
    {
        var provider = Provider(Caller(globalTenant: false, system: false, tenant: NamedTenant));

        var removed = await provider.Delete(Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        removed.Messages.ShouldContain(message => message.Code == "SETTINGS-102950");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8232")]
    [InlineData(true, false, false, true)]   // a caller acting in the global tenant
    [InlineData(false, true, false, true)]   // a system context working for no tenant
    [InlineData(false, true, true, false)]   // a system context working for a named tenant: its row would belong to that tenant
    [InlineData(false, false, true, false)]  // a caller acting in a named tenant
    public void OnlyTheGlobalTenantOrASystemContextForNoTenantMayWriteAServerSetting(bool globalTenant, bool system, bool forATenant, bool admitted)
    {
        var provider = Provider(Caller(globalTenant, system, forATenant ? NamedTenant : null));

        provider.Admits(Row()).IsSuccess.ShouldBe(admitted);
        provider.AdmitsRemoval(Guid.CreateVersion7()).IsSuccess.ShouldBe(admitted);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8232")]
    public void AProviderBuiltWithoutTheAccessorRefusesEveryWriteNeverLetsOneThrough()
    {
        var provider = new ServerSettingConfigurationProvider(
            NullLogger<ServerSettingConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "ServerSetting", new Lazy<IDescriptionWriter>(() => throw new InvalidOperationException("not used")),
            new Lazy<IDescriptionQueries>(() => throw new InvalidOperationException("not used")));

        var admitted = provider.Admits(Row());

        admitted.IsFailure.ShouldBeTrue();
        admitted.Messages[^1].Code.ShouldBe("SETTINGS-60388");
    }

    private static ServerSettingConfigurationProvider Provider(IAuthenticationContext caller)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller);
        return new ServerSettingConfigurationProvider(
            NullLogger<ServerSettingConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            "PlatformConfiguration", "settings", "ServerSetting", new Lazy<IDescriptionWriter>(() => throw new InvalidOperationException("not used")),
            new Lazy<IDescriptionQueries>(() => throw new InvalidOperationException("not used")), accessor.Object);
    }

    private static IAuthenticationContext Caller(bool globalTenant, bool system, Guid? tenant)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal);
        if (globalTenant)
            claims["globalTenant"] = "true";

        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.Claims).Returns(claims);
        caller.SetupGet(c => c.IsSystemContext).Returns(system);
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        return caller.Object;
    }

    private static ServerSettingImplementationConfiguration Row() => new()
    {
        Name = "MaxRows",
        DataType = "Integer",
        SettingValue = "10",
        IsActive = true,
    };
}
