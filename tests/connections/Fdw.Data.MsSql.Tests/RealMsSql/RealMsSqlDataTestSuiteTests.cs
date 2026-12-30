using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.DataTests;
using Fdw.Services.DataTests.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A data test suite saves, reads back and versions on a real SQL Server (FDW-9687).</summary>
public sealed class RealMsSqlDataTestSuiteTests(DataTestSuiteDatabaseFixture fixture) : IClassFixture<DataTestSuiteDatabaseFixture>
{
    private const string FirstText = """
        Feature: Orders stay clean
          Scenario: Orders are there
            Given the data set "Orders"
            Then "Orders" holds at least 2 rows
          Scenario Outline: A column holds one value
            Given the data set "Orders"
            Then the column "Status" of "Orders" equals "<status>"
            Then the moon is full
            Examples:
              | status |
              | Open   |
              | Closed |
        """;

    private const string SecondText = """
        Feature: Orders stay clean
          Scenario: Nothing is priced below zero — Zürich
            Given the data set "Orders"
            Then no rows of "Orders" match Price < 0
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void WritesBothChildListsOfASuite()
    {
        var lists = ConfigurationChildCommands.Check(
            typeof(DataTestSuiteImplementationConfiguration), "DataTestSuite", "DataTestSuite", NullLogger<RealMsSqlDataTestSuiteTests>.Instance);

        Succeeds(lists);
        // A list the mapper does not take as child records is not walked, and its rows would never be written.
        lists.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavesReadsBackAndVersions()
    {
        var suites = await Provider();
        var suite = Suite(FirstText);

        var saved = await suites.SaveSuite(suite, TestContext.Current.CancellationToken);

        Succeeds(saved);
        // The step no keyword reads is listed once for each case the outline makes.
        saved.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(2);
        saved.ShouldHaveSucceeded().Select(step => (step.Scenario, step.Line, step.Text))
            .ShouldAllBe(step => step.Scenario == "A column holds one value" && step.Line == 8 && step.Text == "the moon is full");

        var read = await (await Provider()).Get(suite.Name, TestContext.Current.CancellationToken);
        Succeeds(read);
        var copy = read.ShouldHaveSucceeded().ShouldNotBeNull();
        copy.Owner.ShouldBe("dana");
        copy.FeatureText.ShouldBe(FirstText);
        copy.Language.ShouldBe("en");
        copy.Tags.Select(tag => tag.Name).OrderBy(name => name, StringComparer.Ordinal).ShouldBe(["nightly", "orders"]);
        copy.Cases.OrderBy(c => c.Ordinal).Select(c => c.Name)
            .ShouldBe(["Orders are there", "A column holds one value", "A column holds one value"]);

        copy.FeatureText = SecondText;
        var again = await suites.SaveSuite(copy, TestContext.Current.CancellationToken);

        Succeeds(again);
        again.ShouldHaveSucceeded().ShouldNotBeNull().ShouldBeEmpty();
        var changed = await (await Provider()).Get(suite.Name, TestContext.Current.CancellationToken);
        Succeeds(changed);
        changed.ShouldHaveSucceeded().ShouldNotBeNull().FeatureText.ShouldBe(SecondText);
        changed.ShouldHaveSucceeded().Cases.Select(c => c.Name).ShouldBe(["Nothing is priced below zero — Zürich"]);

        var versions = await fixture.Rows(
            "SELECT c.IsCurrent FROM testing.DataTestSuiteConfiguration c JOIN testing.DataTestSuite s ON s.RowId = c.DataTestSuiteRowId WHERE s.[Name] = @name",
            ("@name", suite.Name));
        versions.Count.ShouldBe(2);
        versions.Count(row => (bool)row["IsCurrent"]!).ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavingUnderTheSameNameUpdatesTheSuite()
    {
        var first = Suite(FirstText);
        Succeeds(await (await Provider()).SaveSuite(first, TestContext.Current.CancellationToken));
        var second = Suite(SecondText);
        second.Name = first.Name;

        Succeeds(await (await Provider()).SaveSuite(second, TestContext.Current.CancellationToken));

        var read = await (await Provider()).Get(first.Name, TestContext.Current.CancellationToken);
        Succeeds(read);
        read.ShouldHaveSucceeded().ShouldNotBeNull().FeatureText.ShouldBe(SecondText);
        (await fixture.Rows("SELECT RowId FROM testing.DataTestSuite WHERE [Name] = @name AND IsCurrent = 1", ("@name", first.Name))).Count.ShouldBe(1);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("")]
    [InlineData("this is not Gherkin")]
    public async Task WritesNothingForTextItCannotRead(string text)
    {
        var suites = await Provider();
        var suite = Suite(text);

        var saved = await suites.SaveSuite(suite, TestContext.Current.CancellationToken);
        var throughSave = await suites.Save(suite, "DataTestSuite", "DataTestSuite", suite.Name, TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        throughSave.IsFailure.ShouldBeTrue();
        (await fixture.Rows("SELECT RowId FROM testing.DataTestSuite WHERE [Name] = @name", ("@name", suite.Name))).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RefusesCasesThatAreNotThoseOfTheText()
    {
        var suites = await Provider();
        var suite = Suite(SecondText);
        suite.Cases = [new DataTestCaseConfiguration { Name = "Made up", Ordinal = 0 }];

        var written = await suites.Written(suite, null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ListsAndDeletes()
    {
        var suites = await Provider();
        var first = Suite(SecondText);
        var second = Suite(SecondText);
        Succeeds(await suites.SaveSuite(first, TestContext.Current.CancellationToken));
        Succeeds(await suites.SaveSuite(second, TestContext.Current.CancellationToken));

        var listed = await (await Provider()).Get(TestContext.Current.CancellationToken);

        Succeeds(listed);
        var names = listed.ShouldHaveSucceeded().ShouldNotBeNull().Select(s => s.Name).ToList();
        names.ShouldContain(first.Name);
        names.ShouldContain(second.Name);

        var deleted = await suites.Delete(first.Name, TestContext.Current.CancellationToken);

        Succeeds(deleted);
        // A read by a name with no current suite answers a None: nothing found, and no failure.
        var gone = await (await Provider()).Get(first.Name, TestContext.Current.CancellationToken);
        gone.IsNone.ShouldBeTrue(gone.CurrentMessage);
        (await (await Provider()).Get(second.Name, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task KeepsAStepNoKeywordReadsAndSaysWhy()
    {
        var suites = await Provider();
        var suite = Suite("""
            Feature: Sampling
              Scenario: A step of no keyword
                Given the data set "Orders"
                Sample the data set "Orders"
            """);

        var saved = await suites.SaveSuite(suite, TestContext.Current.CancellationToken);

        Succeeds(saved);
        saved.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem().Reason.ShouldContain("no keyword reads 'Sample'");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task WritesNothingForASuiteWithNoOwner()
    {
        var suites = await Provider();
        var suite = Suite(SecondText);
        suite.Owner = string.Empty;

        var saved = await suites.SaveSuite(suite, TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        (await fixture.Rows("SELECT RowId FROM testing.DataTestSuite WHERE [Name] = @name", ("@name", suite.Name))).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASuiteIsReadOnlyInItsTenant()
    {
        var own = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var suite = Suite(FirstText);
        Succeeds(await (await Provider(own)).SaveSuite(suite, TestContext.Current.CancellationToken));
        var member = Guid.CreateVersion7();
        var outsider = Guid.CreateVersion7();
        await fixture.Rows(
            "IF USER_ID(N'suite_reader') IS NULL BEGIN CREATE USER suite_reader WITHOUT LOGIN; GRANT SELECT ON SCHEMA::testing TO suite_reader; END; "
            + "INSERT tenant.UserTenantsConfiguration (UserId, TenantId, UserTenantsId) VALUES (@member, @own, NEWID()), (@outsider, @other, NEWID());",
            ("@member", member), ("@outsider", outsider), ("@own", own), ("@other", other));

        (await RowsSeenBy(member, own, suite.Name)).ShouldBe([1, 1, 2, 3]);
        (await RowsSeenBy(outsider, other, suite.Name)).ShouldBe([0, 0, 0, 0]);
    }

    // The rows of the suite's four tables a database user under the policy sees, signed in as a person in a tenant.
    private async Task<int[]> RowsSeenBy(Guid user, Guid tenant, string name)
    {
        var seen = await fixture.Rows(
            // The suite's rows are noted before the policy applies, so a child table is counted on its own policy and not through its parent's.
            "DECLARE @suite TABLE (RowId INT); INSERT @suite SELECT RowId FROM testing.DataTestSuite WHERE [Name] = @name; "
            + "EXEC sys.sp_set_session_context N'UserId', @user; EXEC sys.sp_set_session_context N'TenantId', @tenant; EXECUTE AS USER = N'suite_reader'; "
            + "SELECT (SELECT COUNT(*) FROM testing.DataTestSuite s WHERE s.[Name] = @name) AS Suites, "
            + "(SELECT COUNT(*) FROM testing.DataTestSuiteConfiguration c WHERE c.DataTestSuiteRowId IN (SELECT RowId FROM @suite)) AS Configurations, "
            + "(SELECT COUNT(*) FROM testing.DataTestSuiteTag t JOIN testing.DataTestSuiteConfiguration c ON c.RowId = t.DataTestSuiteConfigurationRowId "
            + "WHERE c.DataTestSuiteRowId IN (SELECT RowId FROM @suite)) AS Tags, "
            + "(SELECT COUNT(*) FROM testing.DataTestCase k JOIN testing.DataTestSuiteConfiguration c ON c.RowId = k.DataTestSuiteConfigurationRowId "
            + "WHERE c.DataTestSuiteRowId IN (SELECT RowId FROM @suite)) AS Cases;",
            ("@user", user), ("@tenant", tenant), ("@name", name));
        var row = seen.ShouldHaveSingleItem();
        return [(int)row["Suites"]!, (int)row["Configurations"]!, (int)row["Tags"]!, (int)row["Cases"]!];
    }

    // A refusal says why in its messages, so a failed assertion prints all of them.
    private static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static void Succeeds<T>(Result<T> result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static DataTestSuiteImplementationConfiguration Suite(string text) => new()
    {
        Name = $"orders-{Guid.CreateVersion7():N}",
        Owner = "dana",
        FeatureText = text,
        Language = "en",
        Tags = [new DataTestSuiteTagConfiguration { Name = "orders" }, new DataTestSuiteTagConfiguration { Name = "nightly" }],
    };

    private async Task<DataTestSuiteConfigurationProvider> Provider(Guid? tenant = null)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(
            await fixture.Store(), tenant is { } id ? () => fixture.OpenIn(id) : fixture.Open);
        var suites = new DataTestSuiteConfigurationProvider(
            NullLogger<DataTestSuiteConfigurationProvider>.Instance, gateway, DataTestSuiteDatabaseFixture.StoreName, DataTestSuiteDatabaseFixture.Schema, "DataTestSuite");
        suites.Register("DataTestSuite", new DataTestSuiteImplementationConfigurationProvider(
            NullLogger<DataTestSuiteImplementationConfigurationProvider>.Instance,
            gateway,
            DataTestSuiteDatabaseFixture.StoreName,
            DataTestSuiteDatabaseFixture.Schema,
            "DataTestSuiteConfiguration"));
        return suites;
    }
}
