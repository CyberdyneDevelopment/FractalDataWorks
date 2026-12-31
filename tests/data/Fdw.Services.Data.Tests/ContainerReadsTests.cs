using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Builders;
using Fdw.Services.Data.Caching;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A container that states who may read it is read by nobody else, and one that states nothing is read as before. The containers are those the store builder
/// makes of the configuration, so what is judged is what a host has at run time.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class ContainerReadsTests
{
    private const string AdminRole = "Admin";
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public async Task AContainerThatStatesNothingIsReadByAnyone()
    {
        var container = await Container("Orders");

        Refusal(Query(), container, Caller()).ShouldBeNull();
        Refusal(Query(), container, null).ShouldBeNull();
    }

    [Theory]
    [InlineData("payroll:read", null)]
    [InlineData("payroll:*", null)]
    [InlineData("orders:read", "DATA-101000")]
    [InlineData(null, "DATA-101000")]
    public async Task AContainerThatAsksForAPermissionIsReadByItsHoldersOnly(string? held, string? code)
        => Refusal(Query(), await Container("Payroll"), Caller(permissions: held is null ? [] : [held])).ShouldBe(code);

    [Fact]
    public async Task ARestrictedContainerIsNotReadWithoutACaller()
    {
        Refusal(Query(), await Container("Payroll"), null).ShouldBe("DATA-51031");
        Refusal(Query(), await Container("Orders", new DataPathPolicyConfiguration { PolicyName = "PublicRead" }), null).ShouldBe("DATA-51031");
    }

    [Fact]
    public async Task TheSystemContextReadsARestrictedContainer()
        => Refusal(Query(), await Container("Payroll", new DataPathPolicyConfiguration { PolicyName = "DenyAll" }), Caller(isSystem: true)).ShouldBeNull();

    [Fact]
    public void ADataSetReadThatStatesDatumTypesIsRefused()
    {
        foreach (var query in new[]
        {
            new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = [Fdw.Schema.DatumTypes.Metadata] },
            new QueryCommand<Dictionary<string, object?>> { LeftOutDatumTypes = [Fdw.Schema.DatumTypes.Metadata] },
        })
        {
            ContainerReads.DataSetAdmission(query, "Teams", NullLogger<ContainerReadsTests>.Instance).Messages[^1].Code.ShouldBe("DATUMREAD-20002");
        }

        ContainerReads.DataSetAdmission(new QueryCommand<Dictionary<string, object?>>(), "Teams", NullLogger<ContainerReadsTests>.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AWriteIsNotJudged()
        => Refusal(Mock.Of<IDataCommand>(), await Container("Payroll"), Caller()).ShouldBeNull();

    [Fact]
    public async Task ATextSearchAndAVectorSearchAreReads()
    {
        Refusal(Mock.Of<IFindCommand>(), await Container("Payroll"), Caller()).ShouldBe("DATA-101000");
        Refusal(Mock.Of<IVectorizedDataCommand>(), await Container("Payroll"), Caller()).ShouldBe("DATA-101000");
    }

    [Fact]
    public async Task ARestrictedContainerIsNotReadByWayOfAJoin()
    {
        var join = new Mock<IJoinExpression>();
        join.SetupGet(j => j.TargetContainerName).Returns("Payroll");
        var query = new Mock<IQueryCommand>();
        query.SetupGet(q => q.Joins).Returns([join.Object]);

        var container = await Container("Orders");

        Refusal(query.Object, container, Caller()).ShouldBe("DATA-101000");
        Refusal(query.Object, container, Caller(permissions: ["payroll:read"])).ShouldBeNull();
    }

    [Theory]
    [InlineData("PublicRead", null)]
    [InlineData("DenyAll", "CONTAINERREAD-101031")]
    [InlineData("AdminOnly", "CONTAINERREAD-101031")]
    [InlineData("TenantScoped", "CONTAINERREAD-101031")]
    [InlineData("NoSuchPolicy", "DATA-91051")]
    public async Task APolicyOfThePathAdmitsOrRefuses(string policy, string? code)
        => Refusal(Query(), await Container("Orders", new DataPathPolicyConfiguration { PolicyName = policy }), Caller()).ShouldBe(code);

    [Fact]
    public async Task APathForAdministratorsIsReadByAnAdministratorOfThePlatformAndNotOfATenant()
    {
        var container = await Container("Orders", new DataPathPolicyConfiguration { PolicyName = "AdminOnly" });

        Refusal(Query(), container, Caller(roles: [AdminRole], actsInGlobalTenant: true)).ShouldBeNull();
        Refusal(Query(), container, Caller(roles: [AdminRole])).ShouldBe("CONTAINERREAD-101031");
    }

    [Fact]
    public async Task EveryPolicyOfThePathHasToAdmit()
        => Refusal(
            Query(),
            await Container("Orders", new DataPathPolicyConfiguration { PolicyName = "PublicRead" }, new DataPathPolicyConfiguration { PolicyName = "DenyAll" }),
            Caller()).ShouldBe("CONTAINERREAD-101031");

    [Fact]
    public async Task APolicyOfThePlatformIsForEveryCallerAndOneOfAnotherTenantIsNot()
    {
        Refusal(Query(), await Container("Orders", Deny(PlatformTenants.GlobalTenant)), Caller()).ShouldBe("CONTAINERREAD-101031");
        Refusal(Query(), await Container("Orders", Deny(PlatformTenants.DefaultTenant)), Caller()).ShouldBe("CONTAINERREAD-101031");
        Refusal(Query(), await Container("Orders", Deny(Tenant)), Caller()).ShouldBe("CONTAINERREAD-101031");
        Refusal(Query(), await Container("Orders", Deny(Guid.CreateVersion7())), Caller()).ShouldBeNull();
    }

    [Fact]
    public async Task ADeletedPolicyIsNotAsked()
        => Refusal(Query(), await Container("Orders", new DataPathPolicyConfiguration { PolicyName = "DenyAll", IsDeleted = true }), Caller()).ShouldBeNull();

    [Fact]
    public void TheCacheKeepsTheAnswersOfCallersThatMayReadDifferentThingsApart()
    {
        var wide = ReaderPartition.Of(Caller(permissions: ["payroll:read", "orders:read"]));

        ReaderPartition.Of(Caller(permissions: ["orders:read", "payroll:read"])).ShouldBe(wide);
        ReaderPartition.Of(Caller(permissions: ["orders:read"])).ShouldNotBe(wide);
        ReaderPartition.Of(Caller(permissions: ["payroll:read", "orders:read"], roles: [AdminRole])).ShouldNotBe(wide);
        ReaderPartition.Of(Caller(isSystem: true)).ShouldBeEmpty();
        ReaderPartition.Of(null).ShouldBeEmpty();
    }

    private static DataPathPolicyConfiguration Deny(Guid tenant) => new() { PolicyName = "DenyAll", TenantId = tenant };

    private static QueryCommand<Dictionary<string, object?>> Query() => new QueryCommand<Dictionary<string, object?>>();

    // The code of the refusal, or nothing when the read is admitted.
    private static string? Refusal(IGenericCommand command, IDataContainer container, IAuthenticationContext? caller)
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.SetupGet(r => r.AdminRoleName).Returns(AdminRole);
        var admission = ContainerReads.Admission(command, container, new ContainerReader(caller, roles.Object, null), NullLogger<ContainerReadsTests>.Instance);
        return admission.IsSuccess ? null : admission.Messages[^1].Code;
    }

    internal static IAuthenticationContext Caller(bool isSystem = false, string[]? permissions = null, string[]? roles = null, bool actsInGlobalTenant = false)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns("user-7");
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.IsSystemContext).Returns(isSystem);
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.Permissions).Returns(permissions ?? []);
        caller.SetupGet(c => c.Roles).Returns(roles ?? []);
        caller.SetupGet(c => c.Claims).Returns(
            actsInGlobalTenant ? new Dictionary<string, object>(StringComparer.Ordinal) { [ClaimDefinitions.globalTenant.Name] = "true" } : []);
        return caller.Object;
    }

    // Orders states nothing and Payroll asks for payroll:read; the path they share states the policies given.
    internal static async Task<IDataContainer> Container(string name, params DataPathPolicyConfiguration[] policies)
    {
        var builder = new GenericDataStoreBuilder(FormatTypes.NotFound);
        builder.Configure(new DataStoreImplementationConfiguration
        {
            Id = Guid.CreateVersion7(),
            ConnectionId = Guid.CreateVersion7(),
            Name = "Company",
            Paths =
            [
                new DataPathConfiguration
                {
                    Id = Guid.CreateVersion7(),
                    Name = "dbo",
                    PathValue = "dbo",
                    Policies = [.. policies],
                    Containers = [Configured("Orders", null), Configured("Payroll", "payroll:read")],
                },
            ],
        }).IsSuccess.ShouldBeTrue();

        var built = await builder.Build(TestContext.Current.CancellationToken);
        built.HasSucceeded(out var store).ShouldBeTrue(built.CurrentMessage);
        store.ShouldNotBeNull().Paths.Single().Container(name).HasSucceeded(out var container).ShouldBeTrue();
        return container.ShouldNotBeNull();
    }

    private static DataContainerConfiguration Configured(string name, string? permission) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = name,
        TypeId = "Endpoint",
        RequiredPermission = permission,
        Fields = [new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "Id", Ordinal = 0 }],
    };
}
