using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataSets;

/// <summary>
/// The steps of DataSetSourceColumns.feature (FDW-8596): the data set provider is built as its registration builds it, over a stand-in data store
/// domain that answers the containers the background states, and the save's preparation is called as the provider's base calls it before a unit opens.
/// </summary>
[Binding]
internal sealed class DataSetSourceColumnsSteps
{
    private readonly Dictionary<string, DataStoreImplementationConfiguration> _stores = new(StringComparer.Ordinal);
    private readonly List<ChildNarrowing> _narrowings = [];
    private readonly Mock<IDataStoreConfigurationProvider> _storeDomain = new(MockBehavior.Strict);
    private string _store = string.Empty;
    private string _path = string.Empty;
    private Result<IDataStoreImplementationConfiguration>? _storeFailure;
    private CompoundDataSetConfiguration? _dataSet;
    private Result? _outcome;

    [Given("the data store {string} has a path {string} with the container {string} of columns {string}")]
    public void TheStoreHasAContainer(string store, string path, string container, string columns)
    {
        _store = store;
        _path = path;
        _stores[store] = new DataStoreImplementationConfiguration { Name = store, Paths = [new DataPathConfiguration { Name = path, PathValue = path }] };
        TheContainer(path, store, container, columns);
    }

    [Given("the path {string} of {string} has the container {string} of columns {string}")]
    public void TheContainer(string path, string store, string container, string columns)
        => _stores[store].Paths.Single(candidate => string.Equals(candidate.Name, path, StringComparison.Ordinal)).Containers.Add(new DataContainerConfiguration
        {
            Name = container,
            Fields = [.. columns.Split(',', StringSplitOptions.TrimEntries).Select(column => column.Split(':')).Select(parts => new DataContainerFieldConfiguration
            {
                Name = parts[0],
                FrameworkDataType = parts[1].Length > 0 ? parts[1] : null,
            })],
        });

    [Given("a data set {string} whose source {string} reads {string} mapping {string} to {string} and {string} to {string}")]
    public void ADataSet(string name, string source, string container, string firstField, string firstColumn, string secondField, string secondColumn)
    {
        _dataSet = new CompoundDataSetConfiguration { Name = name, Implementation = "Compound" };
        ItsSource(source, container, firstField, firstColumn, secondField, secondColumn);
    }

    [Given("its source {string} reads {string} mapping {string} to {string} and {string} to {string}")]
    public void ItsSource(string source, string container, string firstField, string firstColumn, string secondField, string secondColumn)
        => _dataSet!.Sources.Add(new DataSetSourceConfiguration
        {
            SourceName = source,
            SourceKind = "DataStore",
            DataStoreName = _store,
            PathValue = _path,
            ContainerName = container,
            Mappings =
            [
                new DataSetFieldMappingConfiguration { LogicalFieldName = firstField, PhysicalFieldName = firstColumn, SourceKind = "DataStore", Ordinal = 0 },
                new DataSetFieldMappingConfiguration { LogicalFieldName = secondField, PhysicalFieldName = secondColumn, SourceKind = "DataStore", Ordinal = 1 },
            ],
        });

    [Given("its sources {string} and {string} are joined on {string} with {string} and on {string} with {string}")]
    public void ItsSourcesAreJoined(string left, string right, string firstLeft, string firstRight, string secondLeft, string secondRight)
        => _dataSet!.Joins.Add(new DataSetJoinConfiguration
        {
            LeftSourceName = left,
            RightSourceName = right,
            JoinType = "Inner",
            Ordinal = 1,
            Columns =
            [
                new DataSetJoinColumnConfiguration { LeftFieldName = firstLeft, RightFieldName = firstRight, Ordinal = 1 },
                new DataSetJoinColumnConfiguration { LeftFieldName = secondLeft, RightFieldName = secondRight, Ordinal = 2 },
            ],
        });

    [Given("the read of the data store {string} fails")]
    public void TheStoreReadFails(string store)
        => _storeFailure = Failure.From(new Fdw.Messages.GenericMessage($"the data store '{store}' could not be read"));

    [When("the data set's save is prepared")]
    public async Task TheSaveIsPrepared()
        => _outcome = await Provider().Prepare(_dataSet!, TestContext.Current.CancellationToken);

    [When("the data set is written without being prepared")]
    public async Task WrittenWithoutPreparing()
        => _outcome = await Provider().Written(_dataSet!, null!, TestContext.Current.CancellationToken);

    [Then("the save is refused with the code {string}")]
    public void TheSaveIsRefused(string code)
    {
        _outcome.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _outcome.ShouldNotBeNull().Code.ShouldNotBeNull().Code.ShouldBe(code);
    }

    [Then("the write is refused with the code {string}")]
    public void TheWriteIsRefused(string code)
    {
        _outcome.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _outcome.ShouldNotBeNull().Messages[^1].Code.ShouldBe(code);
    }

    [Then("the refusal says {string}")]
    public void TheRefusalSays(string text)
        => _outcome.ShouldNotBeNull().CurrentMessage.ShouldNotBeNull().ShouldContain(text, Case.Sensitive);

    [Then("the save is prepared")]
    public void TheSaveIsPreparedSuccessfully()
        => _outcome.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_outcome.ShouldNotBeNull().CurrentMessage);

    [Then("the store {string} was read narrowed to the containers {string}")]
    public void TheStoreWasReadNarrowed(string store, string containers)
    {
        var narrowing = _narrowings.ShouldHaveSingleItem();
        narrowing.ChildType.ShouldBe(typeof(DataContainerConfiguration));
        narrowing.Property.ShouldBe(nameof(DataContainerConfiguration.Name));
        narrowing.Values.ShouldBe(containers.Split(',', StringSplitOptions.TrimEntries), ignoreOrder: true);
        _storeDomain.Verify(domain => domain.Get(store, ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the save is refused with the store's failure")]
    public void TheSaveIsRefusedWithTheStoresFailure()
    {
        _outcome.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _outcome.ShouldNotBeNull().CurrentMessage.ShouldBe(_storeFailure.ShouldNotBeNull().CurrentMessage);
    }

    // The provider as its registration builds it; the descriptions are strict stand-ins, because preparing a save never writes one.
    private DataSetConfigurationProvider Provider()
    {
        _storeDomain
            .Setup(domain => domain.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, ChildNarrowing, CancellationToken>((_, _, narrowing, _) => _narrowings.Add(narrowing))
            .ReturnsAsync((string store, int _, ChildNarrowing _, CancellationToken _) => _storeFailure
                ?? Result<IDataStoreImplementationConfiguration>.Succeeded(_stores[store]));

        return new DataSetConfigurationProvider(
            NullLogger<DataSetConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "data", "DataSet",
            new UnavailablePlacement(),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object,
            new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object,
            new Mock<ITransformationAttachmentProvider>(MockBehavior.Strict).Object,
            new Lazy<IDataStoreConfigurationProvider>(() => _storeDomain.Object), new Fdw.Services.Configuration.UnavailableAppLinks());
    }
}
