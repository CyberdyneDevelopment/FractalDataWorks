using Fdw.ServiceTypes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Tests.Search;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-2668: the roles of one person are read by the person's id. Only that person's assignments and their domain rows are read, however many people
/// there are, and an assignment counts only while its domain row is the current one and not deleted.
/// </summary>
public sealed class UserRolesHeldTests
{
    private static readonly Guid Person = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000a");
    private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Admin = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid Viewer = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    // An assignment names its domain row by the row's durable Id (FDW-4240), which every version of the row keeps.
    private static Guid DomainId(int domain) => new(domain, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);

    private static Dictionary<string, object?> Assignment(int key, int domain, string user, Guid role, DateTimeOffset? expires = null, bool deleted = false)
        => InMemoryConfigurationStore.Row(
            ("RowId", key), ("UserRoleId", DomainId(domain)), ("UserId", user), ("RoleId", role), ("TenantId", Tenant), ("ExpiresAt", expires), ("IsDeleted", deleted));

    private static Dictionary<string, object?> Domain(int key, bool current = true)
        => InMemoryConfigurationStore.Row(("RowId", key + 1000), ("Id", DomainId(key)), ("IsCurrent", current));

    // A role's domain row: the role an assignment names exists while this row is current and not deleted (FDW-5222).
    private static Dictionary<string, object?> Role(int key, Guid id, bool deleted = false)
        => InMemoryConfigurationStore.Row(("RowId", key + 2000), ("Id", id), ("IsDeleted", deleted));

    private static IEnumerable<Dictionary<string, object?>> BothRoles => [Role(1, Admin), Role(2, Viewer)];

    // The reader as a host that changes nothing gets it: the authorization option's declared MaxRoleAssignments (FDW-7103).
    private static UserRolesHeld Reader(InMemoryConfigurationStore store)
        => Reader(store, DeclaredSetting.Count<UserRolesHeldTests>(new DefaultAuthorizationServiceType(), "MaxRoleAssignments", null).ShouldHaveSucceeded());

    private static UserRolesHeld Reader(InMemoryConfigurationStore store, int maxAssignments)
        => new(store.Gateways, "PlatformConfiguration", "authz", maxAssignments, NullLogger<UserRolesHeld>.Instance);

    [Fact]
    public async Task APersonsRolesAreTheAssignmentsThatNameThemWithTheirRoleTenantAndExpiry()
    {
        var expires = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration",
            [
                Assignment(1, 11, Person.ToString("D"), Admin),
                Assignment(2, 12, Person.ToString("D"), Viewer, expires),
                Assignment(3, 13, Guid.NewGuid().ToString("D"), Admin),
            ])
            .Holds("UserRole", [Domain(11), Domain(12), Domain(13)])
            .Holds("Role", BothRoles);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.HasSucceeded(out var heldValue).ShouldBeTrue(held.CurrentMessage);
        heldValue!.ToArray().ShouldBe(new[] { new HeldRole(Admin, Tenant, null), new HeldRole(Viewer, Tenant, expires) });
    }

    [Fact]
    public async Task TheRowsReadToResolveOnePersonDoNotGrowWithTheNumberOfPeople()
    {
        var others = Enumerable.Range(100, 5000).Select(key => Assignment(key, key, Guid.NewGuid().ToString("D"), Admin)).ToList();
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin), Assignment(2, 12, Person.ToString("D"), Viewer), .. others])
            .Holds("UserRole", [Domain(11), Domain(12), .. others.Select(row => Domain(Convert.ToInt32(row["RowId"])))])
            .Holds("Role", BothRoles);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.Count.ShouldBe(2);
        // The person's two assignments, their two domain rows, then the two roles they name: nothing of the 5000 others.
        store.RowsReturned.ShouldBe(6);
        store.Queries.ToArray().ShouldBe(new[] { "UserRoleConfiguration", "UserRole", "Role" });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAssignmentIsFoundWhicheverWayTheIdWasSpelled(bool upper)
    {
        var spelled = upper ? Person.ToString("D").ToUpperInvariant() : Person.ToString("D").ToLowerInvariant();
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, spelled, Admin)])
            .Holds("UserRole", [Domain(11)])
            .Holds("Role", BothRoles);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldHaveSingleItem().RoleId.ShouldBe(Admin);
    }

    [Fact]
    public async Task AServiceIdentityIsNotAPersonAndMatchesNobody()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, "fdw.scheduler", Admin)])
            .Holds("UserRole", [Domain(11)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAssignmentWhoseDomainRowIsNoLongerCurrentIsLeftOut()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin), Assignment(2, 12, Person.ToString("D"), Viewer)])
            .Holds("UserRole", [Domain(11, current: false), Domain(12)])
            .Holds("Role", BothRoles);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldHaveSingleItem().RoleId.ShouldBe(Viewer);
    }

    [Fact]
    public async Task ADeletedAssignmentIsNotRead()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin, deleted: true)])
            .Holds("UserRole", [Domain(11)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldBeEmpty();
    }

    [Fact]
    public async Task APersonWithNoAssignmentsReadsOnlyTheAssignmentsTable()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Guid.NewGuid().ToString("D"), Admin)])
            .Holds("UserRole", [Domain(11)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldBeEmpty();
        store.Queries.ToArray().ShouldBe(new[] { "UserRoleConfiguration" });
    }

    [Fact]
    public async Task APersonWithMoreAssignmentsThanOneReadCarriesFailsTheReadInsteadOfCuttingTheirRolesShort()
    {
        var many = Enumerable.Range(1, 6).Select(key => Assignment(key, key, Person.ToString("D"), Admin)).ToList();
        var store = new InMemoryConfigurationStore().Holds("UserRoleConfiguration", many).Holds("UserRole", []);

        var held = await Reader(store, 5).Get(Person, TestContext.Current.CancellationToken);

        held.IsFailure.ShouldBeTrue();
        held.CurrentMessage!.ShouldContain("5");
        store.Queries.ToArray().ShouldBe(new[] { "UserRoleConfiguration" });
    }

    [Fact]
    public void TheDeclaredRoleAssignmentCapIsAThousand()
        => new DefaultAuthorizationServiceType().DeclaredDefaults["MaxRoleAssignments"].ShouldBe(1000);

    [Fact]
    public async Task AnAssignmentWithoutARoleFailsTheReadInsteadOfBeingSkipped()
    {
        var withoutRole = InMemoryConfigurationStore.Row(("RowId", 1), ("UserRoleId", DomainId(11)), ("UserId", Person.ToString("D")), ("TenantId", Tenant), ("ExpiresAt", null));
        var store = new InMemoryConfigurationStore().Holds("UserRoleConfiguration", [withoutRole]).Holds("UserRole", [Domain(11)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task AnAssignmentToARoleThatNoLongerExistsFailsTheReadWithItsOwnCode()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin), Assignment(2, 12, Person.ToString("D"), Viewer)])
            .Holds("UserRole", [Domain(11), Domain(12)])
            .Holds("Role", [Role(2, Viewer)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        // FDW-5222: the role was deleted and the assignment was left behind. The read says so, with a code of its own whose category is
        // Conflict (409), rather than handing the caller a role it will not find.
        held.IsFailure.ShouldBeTrue();
        held.Messages[0].Code.ShouldBe("AUTHORIZATION-42795");
        held.CurrentMessage.ShouldNotBeNull().ShouldContain(Admin.ToString("D"));
    }

    [Fact]
    public async Task AnAssignmentToADeletedRoleFailsTheRead()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin)])
            .Holds("UserRole", [Domain(11)])
            .Holds("Role", [Role(1, Admin, deleted: true)]);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.IsFailure.ShouldBeTrue();
        held.Messages[0].Code.ShouldBe("AUTHORIZATION-42795");
    }

    [Fact]
    public async Task OnlyTheRolesThePersonHoldsAreRead()
    {
        var store = new InMemoryConfigurationStore()
            .Holds("UserRoleConfiguration", [Assignment(1, 11, Person.ToString("D"), Admin)])
            .Holds("UserRole", [Domain(11)])
            .Holds("Role", BothRoles);

        var held = await Reader(store).Get(Person, TestContext.Current.CancellationToken);

        held.ShouldHaveSucceeded()!.ShouldHaveSingleItem().RoleId.ShouldBe(Admin);
        store.RowsReturned.ShouldBe(3);
    }
}
