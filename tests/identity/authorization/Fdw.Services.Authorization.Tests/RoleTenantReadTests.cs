using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>FDW-10949: a role found by name under a system context with a tenant is that tenant's own or a shared one.</summary>
[Trait("Category", "Security")]
public sealed class RoleTenantReadTests
{
    private const string Domain = "Role";
    private const string Kind = "Held";
    private const string Name = "Editor";

    private static readonly Guid Acme = Guid.Parse("10949000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10949000-0000-0000-0000-0000000000b2");
    private static readonly Guid Stored = Guid.Parse("10949000-0000-0000-0000-000000000003");

    public static TheoryData<Guid, bool> Holders => new()
    {
        { Acme, true },
        { PlatformTenants.GlobalTenant, true },
        { PlatformTenants.DefaultTenant, true },
        { Beta, false },
    };

    [Theory]
    [MemberData(nameof(Holders))]
    [Trait("Priority", "P0")]
    public async Task ARoleIsFoundInTheTenantAndTheSharedTenantsOnly(Guid holder, bool found)
    {
        var rows = TenantRows<RoleDomainConfiguration>.UnderASystemContextOf(
            Acme, Domain, (new RoleDomainConfiguration { Id = Stored, Name = Name, Domain = Domain, Implementation = Kind }, holder));

        var read = await Roles(rows).Get(Name, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        (read.Value is { } role && role.Id == Stored).ShouldBe(found);
    }

    private static RoleConfigurationProvider Roles(TenantRows<RoleDomainConfiguration> rows)
    {
        var reader = new Mock<IDescriptionReader>();
        reader.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var implementation = new Mock<IImplementationConfigurationProvider<IRoleImplementationConfiguration>>();
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) =>
                GenericResult<IRoleImplementationConfiguration>.Success(new RoleImplementationConfiguration { Id = id }));

        var provider = new RoleConfigurationProvider(
            NullLogger<RoleConfigurationProvider>.Instance, rows.Gateways, TenantRows<RoleDomainConfiguration>.Store, TenantRows<RoleDomainConfiguration>.Schema, Domain,
            Mock.Of<IUserRoleConfigurationProvider>(), Mock.Of<IRolePermissionConfigurationProvider>(), Mock.Of<IDescriptionWriter>(), reader.Object, Mock.Of<IDescriptionQueries>());
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}
