using System;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests;

/// <summary>The organization a list of data sets is narrowed by follows the owner of each data set (FDW-9999).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataIntegrity")]
public sealed class DataSetOwnerOrganizationTests
{
    private static readonly Guid Owner = Guid.Parse("0a000000-0000-0000-0000-000000000009");

    [Fact]
    public void ADataSetAnOrganizationOwnsBelongsToIt() => Owned(DataOptionOwnerKinds.Organization.Name).OrganizationId.ShouldBe(Owner);

    [Fact]
    public void ADataSetAUserOwnsBelongsToNoOrganization() => Owned(DataOptionOwnerKinds.User.Name).OrganizationId.ShouldBeNull();

    // A workspace can move to another organization, and a copy of the organization here would then be wrong.
    [Fact]
    public void ADataSetAWorkspaceOwnsBelongsToNoOrganization() => Owned(DataOptionOwnerKinds.Workspace.Name).OrganizationId.ShouldBeNull();

    [Fact]
    public void ANewOwnerThatIsNotAnOrganizationTakesTheOrganizationAway()
    {
        var orders = Owned(DataOptionOwnerKinds.Organization.Name);

        DataSetOwners.Set(orders, new DataSetOwner(DataOptionOwnerKinds.User.Name, Owner));

        orders.OrganizationId.ShouldBeNull();
    }

    [Fact]
    public void AKindMoveKeepsTheOrganization()
    {
        var moved = new CompoundDataSetConfiguration();

        DataSetOwners.Carry(Owned(DataOptionOwnerKinds.Organization.Name), moved);

        moved.OrganizationId.ShouldBe(Owner);
    }

    private static SimpleDataSetConfiguration Owned(string kind)
    {
        var orders = new SimpleDataSetConfiguration();
        DataSetOwners.Set(orders, new DataSetOwner(kind, Owner));
        return orders;
    }
}
