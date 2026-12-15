using System;
using System.IO;
using System.Linq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests.Permissions;

/// <summary>
/// FDW-9167: the list of seeded permissions that <see cref="AskedPermissionsAreSeededTests"/> compares with is the names the seed inserts, and a person need not keep it in step. The seed is
/// <c>databases-seed/ConfigurationDb/seed</c>, in another repository, so the list is a copy where that repository is absent (the GitHub mirror); where it can be reached this test reads it and
/// fails on any difference in either direction, so a seed that adds or drops a permission fails the round until the list says the same.
/// </summary>
/// <remarks>
/// The seed is found at <c>FDW_TEST_DATABASES_SEED_PATH</c> (a checkout of the databases-seed repository) or, with that unset, in a <c>databases-seed</c> folder beside the repository at any folder above
/// the test output. With neither the test reports a visible skip, never a pass.
/// </remarks>
[Trait("Priority", "P0")]
[Trait("Category", "Authorization")]
public sealed class SeededPermissionsMatchTheSeedTests
{
    private const string SeedPathVariable = "FDW_TEST_DATABASES_SEED_PATH";

    private const int FewestPermissionsASeedFolderGives = 100;

    [Fact]
    public void TheListOfSeededPermissionsIsTheNamesTheSeedInserts()
    {
        var seed = SeedFolder();
        if (seed is null)
            Assert.Skip($"Set {SeedPathVariable} to a checkout of the databases-seed repository, or put one beside this repository, to check the list of seeded permissions against the seed.");

        var inSeed = SeedPermissionCatalogue.OfFolder(seed);

        inSeed.Count.ShouldBeGreaterThan(FewestPermissionsASeedFolderGives, $"the permission inserts of {seed} were not found");
        var seededNotListed = inSeed.Except(SeededPermissions.Names, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var listedNotSeeded = SeededPermissions.Names.Except(inSeed, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        (seededNotListed.Length + listedNotSeeded.Length).ShouldBe(
            0,
            "SeededPermissions (this test project) and the seed differ. Add what the seed inserts to the list, and take out what the seed no longer inserts:\n"
            + $"  the seed inserts and the list lacks: {string.Join(", ", seededNotListed)}\n"
            + $"  the list holds and the seed does not insert: {string.Join(", ", listedNotSeeded)}");
    }

    [Fact]
    public void ASeedFileThatInsertsPermissionsIsReadByTheStatementsItWritesAndNotByItsComments()
    {
        var names = SeedPermissionCatalogue.OfText(
            "-- INSERT INTO authz.Permission (Name) VALUES ('commented:out');\n"
            + "INSERT INTO authz.Permission (Id, [Name], Domain)\n"
            + "SELECT NEWID(), v.Name, 'Permission'\n"
            + "FROM (VALUES\n"
            + "    ('things:read', 'things'),\n"
            + "    ('settings/role:write', 'settings/role')\n"
            + ") AS v(Name, Domain);\n"
            + "INSERT INTO authz.PermissionConfiguration (PermissionRowId) VALUES ('configured:not');\n"
            + "GO\n"
            + "INSERT INTO authz.RolePermission (RoleId, PermissionName) VALUES ('granted:not', 'x');\n");

        names.ShouldBe(["things:read", "settings/role:write"], ignoreOrder: true);
    }

    private static string? SeedFolder()
    {
        if (Environment.GetEnvironmentVariable(SeedPathVariable) is { Length: > 0 } stated)
        {
            var folder = Path.Combine(stated, "ConfigurationDb", "seed");
            return Directory.Exists(folder)
                ? folder
                : throw new DirectoryNotFoundException($"{SeedPathVariable} is set to '{stated}', which holds no ConfigurationDb/seed folder.");
        }

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var beside = Path.Combine(directory.FullName, "databases-seed", "ConfigurationDb", "seed");
            if (Directory.Exists(beside))
                return beside;
        }

        return null;
    }
}
