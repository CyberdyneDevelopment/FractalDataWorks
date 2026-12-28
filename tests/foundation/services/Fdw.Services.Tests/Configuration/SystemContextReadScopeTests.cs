using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-10867: a configuration read by name or by query under a system context carrying a tenant is limited to the rows of
/// that tenant and of the shared (global, default) tenants, whatever the visibility group, when the domain's record holds
/// its tenant; it is not narrowed otherwise. A system context reads every tenant's rows in the database
/// (<c>security.fn_TenantFilter</c> does not narrow it), so the limit is in the query the factory builds. A system context is
/// no person, so the scope never excludes a row narrowed to an organization or a Restricted row — both read only from a
/// system context (FDW-1086) — which are the tenant's own (revision 5, on Release-Supervisor's correction).
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class SystemContextReadScopeTests
{
    private const string Store = "PlatformConfiguration";
    private static readonly Guid Acme = Guid.Parse("10867000-0000-0000-0000-0000000000a1");

    private static readonly string[] VersionColumns = ["Name", "IsCurrent", "IsDeleted"];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AReadByNameUnderASystemContextSeesTheTenantAndTheSharedTenants()
    {
        var find = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace").Find(Store, "workspace", "Depot", Acme);

        TenantSet(find).ShouldBe([Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheScopeAddsOnlyTheTenantConditionSoAnOrgOrRestrictedRowIsNotExcluded()
    {
        var find = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace").Find(Store, "workspace", "Depot", Acme);

        // Only the caller's name, the version flags and TenantId are filtered on — no VisibilityGroupId and no other column,
        // so the tenant's own org-narrowed and Restricted rows are still found (FDW-1086).
        Columns(find).ShouldBe([.. VersionColumns, nameof(ITenantOwnedDomainConfiguration.TenantId)], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnOrganizationOwnedReadUnderASystemContextIsScopedToItsTenant()
    {
        // conn.Connection, pipe.Pipeline and data.DataSet are organization-owned; their tables carry TenantId, so a system
        // context read of one by name (FDW-10862, FDW-10863) must be scoped the same as a tenant-owned one.
        var find = new DomainConfigurationCommand<OrganizationOwnedRecord>("Connection").Find(Store, "connection", "Depot", Acme);

        TenantSet(find).ShouldBe([Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant], ignoreOrder: true);
        Columns(find).ShouldBe([.. VersionColumns, nameof(ITenantOwnedDomainConfiguration.TenantId)], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void AReadByNameWithNoSystemTenantIsNotNarrowed()
    {
        var find = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace").Find(Store, "workspace", "Depot");

        TenantScope(find).ShouldBeNull();
        Columns(find).ShouldBe(VersionColumns, ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void ANonTenantOwnedReadIsNotNarrowedEvenUnderASystemContext()
    {
        var find = new DomainConfigurationCommand<DomainConfiguration>("Workspace").Find(Store, "workspace", "Depot", Acme);

        TenantScope(find).ShouldBeNull();
        Columns(find).ShouldBe(VersionColumns, ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AReadOfATableDeclaredToCarryATenantIsScopedThoughItsRecordHasNone()
    {
        // sched.Schedule and sched.Scheduler have a TenantId column and the plain record (FDW-10906).
        var command = new DomainConfigurationCommand<DomainConfiguration>("Schedule", declaresTenant: true);

        TenantSet(command.Find(Store, "sched", "Nightly", Acme)).ShouldBe([Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant], ignoreOrder: true);
        TenantSet(command.Get(Store, "sched", new DomainQuery(null, null, 0, 10, includeTotal: false, null), ["Id"], Acme))
            .ShouldBe([Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant], ignoreOrder: true);
        TenantScope(command.Find(Store, "sched", "Nightly")).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AQueryUnderASystemContextSeesTheTenantAndTheSharedTenants()
    {
        var command = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace")
            .Get(Store, "workspace", new DomainQuery(null, null, 0, 10, includeTotal: false, null), ["Id"], Acme);

        TenantSet(command).ShouldBe([Acme, PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant], ignoreOrder: true);
        Columns(command).ShouldBe(["IsCurrent", "IsDeleted", nameof(ITenantOwnedDomainConfiguration.TenantId)], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void AQueryWithNoSystemTenantIsNotNarrowed()
    {
        var command = new DomainConfigurationCommand<WorkspaceDomainConfiguration>("Workspace")
            .Get(Store, "workspace", new DomainQuery(null, null, 0, 10, includeTotal: false, null), ["Id"]);

        TenantScope(command).ShouldBeNull();
        Columns(command).ShouldBe(["IsCurrent", "IsDeleted"], ignoreOrder: true);
    }

    // The OR group of TenantId conditions the scope adds, wherever it sits, or null when there is none. The scope is the only
    // OR group whose every condition is on TenantId.
    private static FilterGroup? TenantScope(IDataCommand command)
        => Nodes(command).OfType<FilterGroup>().FirstOrDefault(group =>
            group.Operator == LogicalOperator.Or
            && group.Nodes.OfType<IFilterCondition>().Any()
            && group.Nodes.OfType<IFilterCondition>().All(condition =>
                string.Equals(condition.PropertyName, nameof(ITenantOwnedDomainConfiguration.TenantId), StringComparison.Ordinal)));

    // The tenants the scope lets through: the one equal value and the members of the one IN list.
    private static List<object?> TenantSet(IDataCommand command)
    {
        var values = new List<object?>();
        foreach (var condition in TenantScope(command).ShouldNotBeNull().Nodes.OfType<IFilterCondition>())
        {
            if (condition.Value is IEnumerable many and not string)
                values.AddRange(many.Cast<object?>());
            else
                values.Add(condition.Value);
        }

        return values;
    }

    // The distinct columns the whole filter conditions on.
    private static List<string> Columns(IDataCommand command)
        => Nodes(command).OfType<IFilterCondition>().Select(condition => condition.PropertyName).Distinct(StringComparer.Ordinal).ToList();

    private static IEnumerable<IFilterNode> Nodes(IDataCommand command)
        => command is IQueryCommand { Filter.Root: { } root } ? Flatten(root) : [];

    private static IEnumerable<IFilterNode> Flatten(IFilterNode node)
    {
        yield return node;
        if (node is FilterGroup group)
            foreach (var child in group.Nodes.SelectMany(Flatten))
                yield return child;
    }

    // Stands in for an organization-owned domain record (conn.Connection, pipe.Pipeline, data.DataSet): its table carries a
    // TenantId column though the record surfaces only the organization, so a system-context read must still be scoped.
    private sealed class OrganizationOwnedRecord : DomainConfiguration, IOrganizationOwnedDomainConfiguration
    {
        public Guid? OrganizationId { get; set; }
    }
}
