using System;
using System.Threading.Tasks;
using Fdw.Services.Authorization.Configuration;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// Regression tests for reading a user's role assignments by user id (FDW-532 follow-up).
///
/// Root cause guarded here: <c>authz.UserRole.UserId</c> is stored UPPERCASE in the DB, while the
/// token subject GUID arrives lowercase (Guid.ToString() emits lowercase). A case-SENSITIVE compare
/// matches nobody, so EVERY user (admin included) gets ZERO roles -> 0 permissions -> a 401/403
/// cascade.
/// </summary>
/// <remarks>
/// The provider does not own this comparison: a caller of <c>Find</c> states its own predicate, and it only holds if the
/// comparison is not an Ordinal text compare -- a predicate written as <c>ur.UserId == userId</c> reintroduces FDW-532 exactly.
/// These tests pin the predicate such a caller must write, exercised against the REAL provider over a faked store. The production
/// reads of a person's roles ask the database for that person's rows and compare them as Guids (<c>UserRolesHeld</c>,
/// <c>UserPermissionGrants</c>).
/// </remarks>
public class UserRoleConfigurationProviderGetByUserTests
{
    // The live admin Id from the verified production row, shown in both cases.
    private const string AdminIdUpper = "CA520AE5-1234-4ABC-9DEF-0123456789AB";
    private static readonly string AdminIdLower = AdminIdUpper.ToLowerInvariant();

    private static UserRoleConfigurationProvider MakeProvider(params IUserRoleImplementationConfiguration[] storedRows)
        => ConfigurationCatalog.UserRoles(storedRows);

    private static UserRoleImplementationConfiguration Assignment(string userId)
        => new()
        {
            Id = Guid.NewGuid(),
            Name = $"{userId}:role",
            UserId = userId,
            RoleId = Guid.NewGuid(),
        };

    /// <summary>The predicate a caller must supply for a by-user read to survive a case difference.</summary>
    private static Func<IUserRoleImplementationConfiguration, bool> ForUser(string userId)
        => assignment => string.Equals(assignment.UserId, userId, StringComparison.OrdinalIgnoreCase);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    [Trait("Issue", "FDW-532")]
    public async Task FindByUserMatchesWhenStoredUpperAndQueriedLower()
    {
        // Arrange: stored row is UPPERCASE (as the DB stores it); query is lowercase (token subject).
        var provider = MakeProvider(Assignment(AdminIdUpper));

        // Act
        var result = await provider.Find(ForUser(AdminIdLower), TestContext.Current.CancellationToken);

        // Assert: the assignment IS returned despite the case difference.
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(1);
        resultValue[0].UserId.ShouldBe(AdminIdUpper);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    [Trait("Issue", "FDW-532")]
    public async Task FindByUserMatchesWhenStoredLowerAndQueriedUpper()
    {
        // Arrange: reverse direction — stored lowercase, queried uppercase.
        var provider = MakeProvider(Assignment(AdminIdLower));

        // Act
        var result = await provider.Find(ForUser(AdminIdUpper), TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(1);
        resultValue[0].UserId.ShouldBe(AdminIdLower);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    [Trait("Issue", "FDW-532")]
    public async Task FindByUserReturnsAllAssignmentsForUserAcrossCase()
    {
        // Arrange: a user with two role assignments stored UPPERCASE, plus an unrelated user's row.
        var other = Guid.NewGuid().ToString().ToUpperInvariant();
        var provider = MakeProvider(
            Assignment(AdminIdUpper),
            Assignment(AdminIdUpper),
            Assignment(other));

        // Act: query lowercase.
        var result = await provider.Find(ForUser(AdminIdLower), TestContext.Current.CancellationToken);

        // Assert: exactly the two admin assignments, none of the other user's.
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(2);
        resultValue.ShouldAllBe(ur => string.Equals(ur.UserId, AdminIdUpper, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Authorization")]
    [Trait("Issue", "FDW-532")]
    public async Task FindByUserReturnsEmptyForGenuinelyDifferentUser()
    {
        var provider = MakeProvider(Assignment(AdminIdUpper));

        var result = await provider.Find(
            ForUser(Guid.NewGuid().ToString()), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.ShouldBeEmpty();
    }

    /// <summary>
    /// The regression itself, stated directly: an Ordinal predicate is what FDW-532 was.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Authorization")]
    [Trait("Issue", "FDW-532")]
    public async Task FindByUserWithAnOrdinalPredicateMissesTheUserEntirely()
    {
        var provider = MakeProvider(Assignment(AdminIdUpper));

        var result = await provider.Find<IUserRoleImplementationConfiguration>(
            assignment => assignment.UserId == AdminIdLower, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.ShouldBeEmpty(
            "an Ordinal compare on UserId is precisely the FDW-532 defect; callers must use OrdinalIgnoreCase");
    }
}
