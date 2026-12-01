using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>
/// FDW-7988: a run looks a table that is not recorded up on its store's connection, builds it as a recorded container is built, and writes nothing. A table the
/// judgment refuses answers what the recorded read answered; one the connection does not hold is a coded failure; a read that broke is returned as it is.
/// </summary>
[Collection(nameof(LookupProbeCollection))]
public sealed class UnrecordedContainerLookupTests : IDisposable
{
    private static readonly Guid ConnectionId = Guid.NewGuid();

    private readonly TestAccessor _accessor = new();
    private readonly UnrecordedStores _stores;
    private readonly Mock<IUnrecordedContainerJudgment> _judgment = new();
    private readonly Mock<IConnectionConfigurationProvider> _connections = new();
    private readonly Mock<IConnectionProvider> _live = new();
    private readonly Mock<IDataStoreBuilderSelector> _selector = new();
    private readonly Mock<IDataStoreBuilder> _builder = new();
    private readonly IDataContainer _built = Mock.Of<IDataContainer>();
    private readonly IGenericResult<IDataContainer> _recorded = GenericResult<IDataContainer>.Failure(new GenericMessage(MessageSeverity.Error, "not recorded", "DATA-31002"));
    private readonly LookupProbeConnectionType _probe;
    private IDataStoreImplementationConfiguration? _configured;

    public UnrecordedContainerLookupTests()
    {
        _stores = new UnrecordedStores(_accessor);
        _stores.CallerSees("Feeds", ConnectionId, ("tmp", "staging", []));
        _probe = (LookupProbeConnectionType)ConnectionTypes.ByName(LookupProbeConnectionType.OptionName);
        _probe.Reset();
        Connection(LookupProbeSchemaDiscovery.OptionName);
        _live.Setup(l => l.Get("FeedsConnection", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IGenericConnection>.Success(Mock.Of<IGenericConnection>()));
        _judgment.Setup(j => j.Judge("Feeds", "tmp", "orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.NotRecorded("staging")));

        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("orders")).Returns(GenericResult<IDataContainer>.Success(_built));
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Path("tmp")).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        _builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>()))
            .Callback<IGenericConfiguration>(slice => _configured = (IDataStoreImplementationConfiguration)slice)
            .Returns(GenericResult.Success());
        _builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDataStore>.Success(store.Object));
        _selector.Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger?>())).Returns(GenericResult<IDataStoreBuilder>.Success(_builder.Object));
    }

    public void Dispose() => _probe.Reset();

    private void Connection(string discovery)
        => _connections.Setup(c => c.Get(ConnectionId, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(new LookupProbeConnectionConfiguration
            {
                Name = "FeedsConnection",
                Implementation = LookupProbeConnectionType.OptionName,
                SchemaDiscovery = discovery,
            }));

    private UnrecordedContainerLookup Build() => new(
        _judgment.Object,
        _stores.Provider.Object,
        _connections.Object,
        _live.Object,
        new ConfiguredDataStoreProvider(NullLogger<ConfiguredDataStoreProvider>.Instance, _stores.Provider.Object, _selector.Object),
        NullLogger.Instance);

    private Task<IGenericResult<IDataContainer>> Resolve()
        => Build().Resolve(Guid.NewGuid(), "Feeds", "tmp", "orders", _recorded, TestContext.Current.CancellationToken);

    private static IStorageContainer Table(string name)
    {
        var table = new Mock<IStorageContainer> { DefaultValue = DefaultValue.Mock };
        table.SetupGet(t => t.Name).Returns(name);
        table.SetupGet(t => t.Schema.Fields).Returns([]);
        table.SetupGet(t => t.Keys).Returns([]);
        return table.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableTheConnectionHoldsIsBuiltForTheRunAndNothingIsWritten()
    {
        _probe.Answer = (_, name) => GenericResult<IStorageContainer?>.Success(Table(name.ToUpperInvariant()));

        var found = await Resolve();

        found.IsSuccess.ShouldBeTrue(found.CurrentMessage);
        found.Value.ShouldBeSameAs(_built);
        _probe.Calls.ShouldBe(1);
        var path = _configured.ShouldNotBeNull().Paths.Single(candidate => candidate.Name == "tmp");
        path.Containers.Select(container => container.Name).ShouldBe(["orders"]);
        _stores.Provider.Invocations.Select(call => call.Method.Name).ShouldAllBe(name => name == "Get");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableTheJudgmentRefusesAnswersWhatTheRecordedReadAnswered()
    {
        _judgment.Setup(j => j.Judge("Feeds", "tmp", "orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<UnrecordedContainerStanding>.Success(UnrecordedContainerStanding.Refused("hidden")));

        (await Resolve()).ShouldBeSameAs(_recorded);
        _probe.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AJudgmentThatBrokeIsReturnedAndTheConnectionIsNotAsked()
    {
        _judgment.Setup(j => j.Judge("Feeds", "tmp", "orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<UnrecordedContainerStanding>.Failure(new GenericMessage("the judgment broke")));

        var found = await Resolve();

        found.CurrentMessage.ShouldNotBeNull().ShouldContain("the judgment broke");
        _probe.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableTheConnectionDoesNotHoldFailsWithItsCodeInTheMissingCategory()
    {
        _probe.Answer = (_, _) => GenericResult<IStorageContainer?>.Success(null);

        var found = await Resolve();

        found.IsFailure.ShouldBeTrue();
        found.Messages.Select(message => message.Code).ShouldContain("UNRECORDED-31003");
        FailureCategory.IsMissing(found).ShouldBeTrue();
        found.CurrentMessage.ShouldNotBeNull().ShouldContain("'staging'.'orders'");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ALookupThatBrokeIsReturnedAsItIsAndNotAsNotThere()
    {
        _probe.Answer = (_, _) => GenericResult<IStorageContainer?>.Failure(new GenericMessage("the catalog read broke"));

        var found = await Resolve();

        found.CurrentMessage.ShouldNotBeNull().ShouldContain("the catalog read broke");
        found.Messages.Select(message => message.Code).ShouldNotContain("UNRECORDED-31003");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AConnectionThatDoesNotDiscoverCannotLookATableUp()
    {
        Connection("None");

        var found = await Resolve();

        found.IsFailure.ShouldBeTrue();
        found.Messages.Select(message => message.Code).ShouldContain("DATA-41011");
        _probe.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AConnectionThatCannotBeReadIsItsOwnFailure()
    {
        _connections.Setup(c => c.Get(ConnectionId, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("the connection read broke")));

        var found = await Resolve();

        found.Messages.Select(message => message.Code).ShouldContain("UNRECORDED-71006");
        _probe.Calls.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACancelledLookupIsPassedUpAsACancel()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        _probe.Answer = (_, name) => GenericResult<IStorageContainer?>.Success(Table(name));

        await Should.ThrowAsync<OperationCanceledException>(() => Build().Resolve(Guid.NewGuid(), "Feeds", "tmp", "orders", _recorded, cancel.Token));
    }
}
