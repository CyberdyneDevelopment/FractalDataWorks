using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The data test steps that read a container by its address (FDW-9948), over the data test suite tables of a real SQL Server: a container read in
/// pages of its primary key, as the gateway reads one whose connection opens no cursor.
/// </summary>
public sealed class RealMsSqlDataTestContainerStepTests(DataTestSuiteDatabaseFixture fixture) : IClassFixture<DataTestSuiteDatabaseFixture>
{
    private const string Suites = "PlatformConfiguration/testing/DataTestSuite";
    private const string Texts = "PlatformConfiguration/testing/DataTestSuiteConfiguration";

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("no two rows of the container \"" + Texts + "\" share \"RowId\"", "Passed")]
    [InlineData("no two rows of the container \"" + Texts + "\" that match IsCurrent == true AND IsDeleted == false share \"DataTestSuiteRowId\"", "Passed")]
    [InlineData("no two rows of the container \"" + Texts + "\" share \"DataTestSuiteRowId\"", "Failed")]
    [InlineData("no row of the container \"" + Texts + "\" is empty in \"FeatureText\"", "Passed")]
    [InlineData("no row of the container \"" + Texts + "\" is empty in \"VisibilityGroupId\"", "Failed")]
    [InlineData("every \"DataTestSuiteRowId\" of the container \"" + Texts + "\" is held by \"RowId\" of the container \"" + Suites + "\"", "Passed")]
    [InlineData("every \"RowId\" of the container \"" + Texts + "\" is held by \"DataTestSuiteRowId\" of the container \"" + Texts + "\"", "Failed")]
    public async Task AStepReadsTheContainersRows(string step, string outcome)
    {
        await TwoVersionsOfASuite();

        (await Run(step)).ShouldBe(outcome);
    }

    // Two versions of the suite's text hang from its one row, and only one of them is current.
    private async Task TwoVersionsOfASuite()
    {
        const string text = "Feature: Orders\n  Scenario: Orders are there\n    Given the data set \"Orders\"\n";
        var harness = new DataTestRunHarness(fixture);
        var suites = await harness.Suites();
        var saved = (await suites.Get(await harness.Save(text), TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
        saved.FeatureText = text.Replace("are there", "are here", StringComparison.Ordinal);
        DataTestRunHarness.Succeeds(await suites.SaveSuite(saved, TestContext.Current.CancellationToken));
    }

    private async Task<string> Run(string step)
    {
        var sql = new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open);
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => StableRead.OpenContainer(
                command, sql.Container(target), Mock.Of<IDataConnection>(),
                (page, ct) => sql.Execute<IEnumerable<Dictionary<string, object?>>>(page, target, ct),
                target.Container, NullLogger<RealMsSqlDataTestContainerStepTests>.Instance, token));

        var document = DataTestFeatureReader.Read(
            DataTestVocabulary.FromKeywords(NullLogger<RealMsSqlDataTestContainerStepTests>.Instance).ShouldHaveSucceeded(),
            new DataTestSource("steps.feature", "Feature: f\n  Scenario: s\n    Then " + step + "\n", "en"), NullLogger<RealMsSqlDataTestContainerStepTests>.Instance);
        document.IsSuccess.ShouldBeTrue(document.CurrentMessage);
        var ran = await DataTestScenarioRunner.Run(
            document.ShouldHaveSucceeded().Pickles.Single(),
            new DataTestRunContext(gateway.Object, Mock.Of<IDataSetConfigurationProvider>(), Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System),
            TestContext.Current.CancellationToken);
        return ran.Outcome.Name;
    }
}
