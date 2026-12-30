using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Testing.DataTests.Tests;

/// <summary>FDW-9948: the steps that read a container by its address: values held once, a field never empty, values another container holds.</summary>
public sealed class ContainerStepTests
{
    private readonly Mock<IDataGateway> _gateway = new(MockBehavior.Strict);
    private QueryCommand<Dictionary<string, object?>>? _read;

    [Fact]
    public async Task ValuesHeldOncePass()
    {
        Holds("Orders", ["OrderId", "Line"], [1, 1], [1, 2], [2, 1]);

        (await Run("no two rows of the container \"S/dbo/Orders\" share \"OrderId, Line\"")).Outcome.Name.ShouldBe("Passed");
    }

    [Fact]
    public async Task AValueHeldTwiceFailsAndSaysWhich()
    {
        Holds("Orders", ["OrderId", "Line"], [1, 1], [1, 2], [1, 2]);

        var result = await Run("no two rows of the container \"S/dbo/Orders\" share \"OrderId, Line\"");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("'OrderId, Line': 1, 2");
    }

    [Fact]
    public async Task BytesAreComparedByContent()
    {
        Holds("Orders", ["Hash"], [new byte[] { 1, 2 }], [new byte[] { 1, 2 }]);

        (await Run("no two rows of the container \"S/dbo/Orders\" share \"Hash\"")).Steps[0].Reason.ShouldNotBeNull().ShouldContain("0x0102");
    }

    [Fact]
    public async Task AFilterIsSentWithTheRead()
    {
        Holds("Orders", ["Id"], [1]);

        (await Run("no two rows of the container \"S/dbo/Orders\" that match IsCurrent == true share \"Id\"")).Outcome.Name.ShouldBe("Passed");

        _read.ShouldNotBeNull().Filter.ShouldNotBeNull();
    }

    [Fact]
    public async Task AContainersFilterReadsTheScenariosParameter()
    {
        Holds("Orders", ["Id"], [1]);

        (await Run("no two rows of the container \"S/dbo/Orders\" that match Region == {{Region}} share \"Id\"", "Given a parameter \"Region\" is \"west\""))
            .Outcome.Name.ShouldBe("Passed");

        _read.ShouldNotBeNull().Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterCondition>().Value.ShouldBe("west");
    }

    // A container read in pages of its primary key refuses a projection that leaves the key out.
    [Fact]
    public async Task AReadStatesNoProjectionAndAsksForKeysAndMetadata()
    {
        Holds("Orders", ["Id"], [1]);

        await Run("no row of the container \"S/dbo/Orders\" is empty in \"Id\"");

        var read = _read.ShouldNotBeNull();
        read.Projection.ShouldBeNull();
        var returned = read.ReturnedDatumTypes.Select(type => type.Name).ToList();
        returned.ShouldContain("DbKey");
        returned.ShouldContain("Metadata");
        returned.ShouldNotContain("Privileged");
    }

    [Theory]
    [InlineData("", "Passed")]
    [InlineData(null, "Failed")]
    public async Task ANullIsEmptyAndAnEmptyTextIsNot(string? value, string outcome)
    {
        Holds("Orders", ["Region"], ["west"], [value]);

        (await Run("no row of the container \"S/dbo/Orders\" is empty in \"Region\"")).Outcome.Name.ShouldBe(outcome);
    }

    [Fact]
    public async Task AFieldTheContainerDoesNotReturnFails()
    {
        Holds("Orders", ["Id"]);

        var result = await Run("no row of the container \"S/dbo/Orders\" is empty in \"Region\"");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("Region");
    }

    [Fact]
    public async Task ReferencedValuesPassWhateverTheWidthOfTheNumberAndIgnoreAnEmptyOne()
    {
        Holds("Customers", ["RowId"], [1], [2]);
        Holds("Orders", ["CustomerRowId"], [1L], [2L], [null]);

        (await Run("every \"CustomerRowId\" of the container \"S/dbo/Orders\" is held by \"RowId\" of the container \"S/dbo/Customers\""))
            .Outcome.Name.ShouldBe("Passed");
    }

    [Fact]
    public async Task AValueNoReferencedRowHoldsFailsAndSaysWhich()
    {
        Holds("Customers", ["RowId"], [1]);
        Holds("Orders", ["CustomerRowId"], [1], [7]);

        var result = await Run("every \"CustomerRowId\" of the container \"S/dbo/Orders\" is held by \"RowId\" of the container \"S/dbo/Customers\"");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("holds 7 in 'CustomerRowId'");
    }

    [Fact]
    public async Task ReferencesWithADifferentNumberOfFieldsFailWithoutARead()
    {
        var result = await Run("every \"A, B\" of the container \"S/dbo/Orders\" is held by \"RowId\" of the container \"S/dbo/Customers\"");

        result.Outcome.Name.ShouldBe("Failed");
        _read.ShouldBeNull();
    }

    private void Holds(string container, string[] fields, params object?[][] rows) =>
        _gateway.Setup(gateway => gateway.OpenRecordSource(
                It.IsAny<IDataCommand>(), new DataStoreTarget("S", "dbo", container), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
            {
                _read = (QueryCommand<Dictionary<string, object?>>)command;
                return Task.FromResult<Result<IRecordSource<DataRecord>>>(
                    Result<IRecordSource<DataRecord>>.Succeeded(new RowsRecordSource(fields, rows)));
            });

    private async Task<DataTestScenarioResult> Run(string step, string? given = null)
    {
        var document = DataTestFeatureReader.Read(
            DataTestVocabulary.FromKeywords(NullLogger<ContainerStepTests>.Instance).ShouldHaveSucceeded(),
            new DataTestSource("run.feature", "Feature: f\n  Scenario: s\n" + (given is null ? string.Empty : "    " + given + "\n") + "    Then " + step + "\n", "en"), NullLogger<ContainerStepTests>.Instance);
        document.IsSuccess.ShouldBeTrue(document.CurrentMessage);
        return await DataTestScenarioRunner.Run(
            document.ShouldHaveSucceeded().Pickles.Single(),
            new DataTestRunContext(_gateway.Object, Mock.Of<IDataSetConfigurationProvider>(), Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System),
            TestContext.Current.CancellationToken);
    }
}
