using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Fdw.Tests.Shared;

namespace Fdw.Services.Pipelines.Tests.TestSupport;

/// <summary>
/// A REAL domain configuration provider over a faked configuration store.
/// </summary>
/// <remarks>
/// Why not a mock of the provider: these providers are sealed and their reads are not virtual, so
/// nothing can stand in for one. The store is supplied the way production supplies it — domain rows
/// from the gateway, each dispatched to the implementation provider registered for the row's
/// implementation — and a test states only what the store HOLDS.
/// <para>
/// The fake honours the identity filter each read command carries — <c>Name</c> and <c>Id</c> — so
/// a test states "no match" by holding OTHER records rather than by holding none, and a read that
/// ignored the key would fail here instead of passing on an empty store.
/// </para>
/// <para>
/// It deliberately does NOT honour the version predicate (<c>IsCurrent</c>/<c>IsDeleted</c>): these
/// rows carry no version history, so filtering on it would drop every one of them. The consequence
/// is a real gap — no test built on this harness can express "the row exists but is superseded or
/// soft-deleted", which is the one part of the read contract it cannot exercise.
/// </para>
/// <para>
/// A row's id IS the record's id — that is what the domain provider stamps back onto the
/// implementation on every save, so the fake would misreport identity if it minted its own.
/// </para>
/// <para>
/// <see cref="Implementations"/> and <see cref="Saved"/> are exposed so a write test can assert
/// what reached the implementation row, which is where a save actually lands; <see cref="Reads"/>
/// records the ids asked for, so a test can state that a read never happened at all.
/// </para>
/// </remarks>
/// <typeparam name="TProvider">The domain provider under test.</typeparam>
/// <typeparam name="TContract">The domain's implementation contract.</typeparam>
/// <typeparam name="TDomain">
/// The domain's record: <see cref="DomainConfiguration"/>, or the record a domain that lists fields declares. The provider reads its rows as
/// this type, so the fake has to answer for it.
/// </typeparam>
internal sealed class ConfigurationStore<TProvider, TContract, TDomain>
    where TProvider : DomainConfigurationProviderBase<TContract, TDomain>
    where TContract : IImplementationConfiguration
    where TDomain : DomainConfiguration, new()
{
    private readonly List<TDomain> _rows = [];
    private readonly Dictionary<Guid, TContract> _byRow = [];
    private readonly Dictionary<Guid, IGenericMessage> _unreadable = [];
    private readonly List<Guid> _reads = [];
    private IGenericMessage? _readFailure;

    private ConfigurationStore(
        TProvider provider,
        string implementationName,
        Mock<IConfigurationWriteParticipant<TContract>> implementations,
        Mock<IConfigurationGateway> gateway)
    {
        Provider = provider;
        ImplementationName = implementationName;
        Implementations = implementations;
        Gateway = gateway;
    }

    /// <summary>The real provider, reading and writing through the faked store.</summary>
    public TProvider Provider { get; }

    /// <summary>The implementation every row in this store is written under.</summary>
    public string ImplementationName { get; }

    /// <summary>The implementation provider the domain dispatches to.</summary>
    public Mock<IConfigurationWriteParticipant<TContract>> Implementations { get; }

    /// <summary>The faked gateway underneath, for tests that assert on the domain row itself.</summary>
    public Mock<IConfigurationGateway> Gateway { get; }

    /// <summary>The record the last successful save handed to the implementation provider.</summary>
    public TContract? Saved { get; private set; }

    /// <summary>The durable ids this store has been asked for, in the order they were asked.</summary>
    /// <remarks>
    /// A read that short-circuits is only observable as a read that never happened, and the domain
    /// row is where every read starts — so the gateway, not the implementation provider, is where
    /// "was this one ever looked up" can be answered.
    /// </remarks>
    public IReadOnlyList<Guid> Reads => _reads;

    /// <summary>A store, empty, whose rows are written under <paramref name="implementationName"/>.</summary>
    public static ConfigurationStore<TProvider, TContract, TDomain> Empty(
        Func<IConfigurationGatewayProvider, TProvider> create,
        string implementationName,
        Type configurationType)
    {
        var gateway = new Mock<IConfigurationGateway>();
        GatewayWriteTransaction.StubOn(gateway);

        // A save resolves the domain container from the gateway's loaded store before it writes
        // (FDW-892: relationships come from the configured keys), so the store has to answer with a
        // path and a container. Any container will do: the implementation participant is faked, and
        // it is what reads the container's key.
        var container = new Mock<IDataContainer>();
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container(It.IsAny<string>())).Returns(GenericResult<IDataContainer>.Success(container.Object));
        var dataStore = new Mock<IDataStore>();
        dataStore.SetupGet(d => d.Name).Returns(ConfigurationStore.StoreName);
        dataStore.Setup(d => d.Path(It.IsAny<string>())).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        gateway.SetupGet(g => g.DataStores).Returns([dataStore.Object]);
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways
            .Setup(p => p.Get(It.IsAny<string>()))
            .Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        // The provider is built before the gateway is armed: it only stores the reference at
        // construction and reads through it later, so nothing is asked of the gateway yet.
        var store = new ConfigurationStore<TProvider, TContract, TDomain>(
            create(gateways.Object),
            implementationName,
            new Mock<IConfigurationWriteParticipant<TContract>>(),
            gateway);

        // Read late, not at setup time: a test adds rows after the store is built, and the command
        // decides which of them come back.
        gateway
            .Setup(g => g.Execute<IEnumerable<TDomain>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) =>
            {
                store._reads.AddRange(Requested(command));
                return store.FailureFor(command) is { } failure
                    ? GenericResult<IEnumerable<TDomain>>.Failure(failure)
                    : GenericResult<IEnumerable<TDomain>>.Success(store.Matching(command));
            });
        gateway
            .Setup(g => g.Execute<TDomain>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<TDomain>.Success(new TDomain()));

        // Minting a domain row writes it and reads back its key values; saving onto an existing one
        // reads that row's key values. The implementation participant is faked, so any key values
        // stand in for the store's.
        gateway
            .Setup(g => g.Execute<ConfigurationWriteResult>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(
                new ConfigurationWriteResult([], DomainKeys())));
        gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<Dictionary<string, object?>>>.Success([DomainKeys()]));

        store.ImplementationsReadFromWhatIsHeld();
        store.ImplementationsReadSetsFromWhatIsHeld();
        store.SaveSucceeds();

        // The stand-in states the configuration type the real implementation provider saves, so the domain's attach check walks its child lists
        // as it would the real one's (FDW-8314); a stand-in that states none is refused with SERVICES-60006.
        store.Implementations.SetupGet(p => p.ConfigurationType).Returns(configurationType);
        store.Provider.Register(implementationName, store.Implementations.Object);
        return store;
    }

    private static Dictionary<string, object?> DomainKeys()
        => new(StringComparer.Ordinal) { ["RowId"] = 1 };

    /// <summary>A store holding exactly these rows.</summary>
    public static ConfigurationStore<TProvider, TContract, TDomain> Holding(
        Func<IConfigurationGatewayProvider, TProvider> create,
        string implementationName,
        Type configurationType,
        params TContract[] items)
    {
        var store = Empty(create, implementationName, configurationType);
        foreach (var item in items) store.Holds(item);
        return store;
    }

    /// <summary>Adds a record, and the domain row that names it, to what this store holds.</summary>
    public void Holds(TContract item)
    {
        ArgumentNullException.ThrowIfNull(item);

        // One row per id: a store cannot hold the same configuration twice, and appending a second
        // row for an id already held would return one record twice from a single read.
        _byRow[item.Id] = item;
        _rows.RemoveAll(row => row.Id == item.Id);
        _rows.Add(new TDomain
        {
            Id = item.Id,
            Name = item.Name,
            Domain = typeof(TContract).Name,
            Implementation = ImplementationName,
        });
    }

    /// <summary>
    /// The rows this command asks for.
    /// </summary>
    /// <remarks>
    /// The read commands filter on the identity columns — <c>Get(name)</c> on <c>Name</c>,
    /// <c>Get(id)</c> on <c>Id</c>, <c>List</c> on neither — alongside the version predicate. Only
    /// the identity conditions are honoured here: these rows model no version history, so filtering
    /// on <c>IsCurrent</c>/<c>IsDeleted</c> would drop every row. Honouring identity is what lets a
    /// test say "the store holds datasets, but not THIS one" rather than only "the store is empty".
    /// </remarks>
    private List<TDomain> Matching(IDataCommand command)
    {
        if (command is not IQueryCommand { Filter.Root: { } root }) return _rows.ToList();

        var identity = Conditions(root)
            .Where(condition => condition.PropertyName is "Name" or "Id")
            .ToList();

        return _rows.Where(row => identity.TrueForAll(condition => Matches(row, condition))).ToList();
    }

    /// <summary>The durable ids this command names.</summary>
    private static IEnumerable<Guid> Requested(IDataCommand command)
    {
        if (command is not IQueryCommand { Filter.Root: { } root }) yield break;

        foreach (var condition in Conditions(root))
        {
            if (condition.PropertyName is "Id" && condition.Value is Guid id) yield return id;
        }
    }

    private static IEnumerable<IFilterCondition> Conditions(IFilterNode node)
    {
        switch (node)
        {
            case IFilterCondition condition:
                yield return condition;
                break;
            case FilterGroup group:
                foreach (var child in group.Nodes)
                    foreach (var condition in Conditions(child))
                        yield return condition;
                break;
            default:
                break;
        }
    }

    private static bool Matches(TDomain row, IFilterCondition condition)
        => condition.PropertyName switch
        {
            "Name" => string.Equals(row.Name, condition.Value as string, StringComparison.Ordinal),
            "Id" => condition.Value is Guid id && row.Id == id,
            _ => true,
        };

    /// <summary>The failure this read should carry, if any.</summary>
    private IGenericMessage? FailureFor(IDataCommand command)
    {
        if (_readFailure is { } everything) return everything;

        foreach (var id in Requested(command))
        {
            if (_unreadable.TryGetValue(id, out var failure)) return failure;
        }

        return null;
    }

    /// <summary>Makes every read of this store fail.</summary>
    public void CannotBeRead(IGenericMessage message) => _readFailure = message;

    /// <summary>Makes reads of ONE record fail, leaving every other record readable.</summary>
    /// <remarks>
    /// A whole-store failure cannot express "this one failed and that one was never touched" — both
    /// would fail, and the caller's short-circuit would be indistinguishable from its absence.
    /// </remarks>
    public void CannotBeRead(Guid id, IGenericMessage message) => _unreadable[id] = message;

    /// <summary>Makes the implementation read fail carrying no message at all.</summary>
    /// <remarks>
    /// The only way to reach a caller's "the provider failed but said nothing" branch: every
    /// <see cref="GenericResult"/> failure carries a message by construction, so the result itself
    /// has to be stood in for.
    /// </remarks>
    public void ReadFailsWithoutMessage()
    {
        var failure = new Mock<IGenericResult<TContract>>();
        failure.SetupGet(r => r.IsSuccess).Returns(false);
        failure.SetupGet(r => r.CurrentMessage).Returns((string?)null);
        failure.SetupGet(r => r.Messages).Returns(new List<Fdw.Messages.IGenericMessage>());

        Implementations
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(failure.Object);
        Implementations
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(failure.Object);

        var setFailure = new Mock<IGenericResult<IReadOnlyDictionary<Guid, TContract>>>();
        setFailure.SetupGet(r => r.IsSuccess).Returns(false);
        setFailure.SetupGet(r => r.CurrentMessage).Returns((string?)null);
        setFailure.SetupGet(r => r.Messages).Returns(new List<Fdw.Messages.IGenericMessage>());
        Implementations
            .Setup(p => p.GetSet(It.IsAny<IEnumerable<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(setFailure.Object);
    }

    /// <summary>Makes the implementation read answer from what this store holds.</summary>
    /// <remarks>A list read asks for each record whole; a single read asks for it to a depth.</remarks>
    private void ImplementationsReadFromWhatIsHeld()
    {
        Implementations
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) => Task.FromResult(
                _byRow.TryGetValue(id, out var item)
                    ? GenericResult<TContract>.Success(item)
                    : GenericResult<TContract>.Success(default!)));
        Implementations
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int _, CancellationToken _) => Task.FromResult(
                _byRow.TryGetValue(id, out var item)
                    ? GenericResult<TContract>.Success(item)
                    : GenericResult<TContract>.Success(default!)));
    }

    /// <summary>Makes the implementation set read answer from what this store holds, keyed by the id each was asked under.</summary>
    private void ImplementationsReadSetsFromWhatIsHeld()
        => Implementations
            .Setup(p => p.GetSet(It.IsAny<IEnumerable<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((IEnumerable<Guid> ids, int _, CancellationToken _) => Task.FromResult<IGenericResult<IReadOnlyDictionary<Guid, TContract>>>(
                GenericResult<IReadOnlyDictionary<Guid, TContract>>.Success(
                    ids.Where(_byRow.ContainsKey).Distinct().ToDictionary(id => id, id => _byRow[id]))));

    /// <summary>Makes the implementation write succeed, handing back the record it was given.</summary>
    public void SaveSucceeds()
        => Implementations
            .Setup(p => p.Save(It.IsAny<TContract>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TContract record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) =>
            {
                Saved = record;
                return GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], new Dictionary<string, object?>(StringComparer.Ordinal)));
            });

    /// <summary>Makes the implementation write fail.</summary>
    public void SaveFails(IGenericMessage message)
        => Implementations
            .Setup(p => p.Save(It.IsAny<TContract>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Failure(message));

    /// <summary>Makes the implementation write fail carrying no message at all.</summary>
    /// <remarks>See <see cref="ReadFailsWithoutMessage"/> for why the result is stood in for.</remarks>
    public void SaveFailsWithoutMessage()
    {
        var failure = new Mock<IGenericResult<ConfigurationWriteResult>>();
        failure.SetupGet(r => r.IsSuccess).Returns(false);
        failure.SetupGet(r => r.CurrentMessage).Returns((string?)null);
        failure.SetupGet(r => r.Messages).Returns(new List<Fdw.Messages.IGenericMessage>());

        Implementations
            .Setup(p => p.Save(It.IsAny<TContract>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(failure.Object);
    }
}

/// <summary>Convenience constructors for the stores these tests use.</summary>
/// <remarks>
/// Each names the implementation production actually writes under for that domain, so a save in a
/// test reaches the same registered provider it would reach in the running system.
/// </remarks>
internal static class ConfigurationStore
{
    /// <summary>The configuration store every provider here reads and writes.</summary>
    public const string StoreName = "PlatformConfiguration";

    /// <summary>The implementation name the DataSet domain writes under.</summary>
    public const string DataSetsImplementation = "DataSet";

    /// <summary>The datasets this store holds.</summary>
    public static ConfigurationStore<DataSetConfigurationProvider, IDataSetImplementationConfiguration, DataSetDomainConfiguration> DataSets(
        params IDataSetImplementationConfiguration[] items)
        => ConfigurationStore<DataSetConfigurationProvider, IDataSetImplementationConfiguration, DataSetDomainConfiguration>.Holding(
            NewDataSetProvider, DataSetsImplementation, typeof(SimpleDataSetConfiguration), items);

    private static DataSetConfigurationProvider NewDataSetProvider(IConfigurationGatewayProvider gateways)
        => new(NullLogger<DataSetConfigurationProvider>.Instance, gateways, StoreName, "data", "DataSet", new Fdw.Services.Configuration.UnavailablePlacement(),
            DescriptionWriter(), DescriptionReader(), DescriptionQueries(),
            new Mock<Fdw.Services.Data.Transformations.ITransformationAttachmentProvider>(MockBehavior.Strict).Object,
            new global::System.Lazy<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(() => new Mock<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(MockBehavior.Strict).Object), new UnavailableAppLinks());

    // A data set read of one record reads its own description through the query parts (FDW-8143); this store holds none. A list read would join them, which these tests
    // make none of, so the strict mock answers nothing else.
    private static Fdw.Services.Descriptions.IDescriptionQueries DescriptionQueries()
    {
        var queries = new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict);
        queries
            .Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));
        return queries.Object;
    }

    // A data set read fills each description from the descriptions table (FDW-6208); this store holds none, so the reader answers every set empty and nothing stands in for a text.
    private static Fdw.Services.Descriptions.Abstractions.IDescriptionReader DescriptionReader()
    {
        var none = new Dictionary<Guid, Fdw.Services.Descriptions.Abstractions.DescriptionEntry>();
        var reader = new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict);
        reader
            .Setup(r => r.ReadMany(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, Fdw.Services.Descriptions.Abstractions.DescriptionEntry>>.Success(none));
        reader
            .Setup(r => r.ReadOwnedBy(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, Fdw.Services.Descriptions.Abstractions.DescriptionEntry>>.Success(none));
        return reader.Object;
    }

    // A data set save writes its descriptions in its own unit (FDW-6121); this store holds no descriptions, so the writer states a language and accepts every write.
    private static Fdw.Services.Descriptions.IDescriptionWriter DescriptionWriter()
    {
        var done = Task.FromResult<IGenericResult>(GenericResult.Success());
        var writer = new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<string>.Success("en-US"));
        writer
            .Setup(w => w.Save(
                It.IsAny<Fdw.Services.Descriptions.Abstractions.DescriptionKey>(), It.IsAny<string>(), It.IsAny<Fdw.Services.Descriptions.Abstractions.DescriptionOwner?>(),
                It.IsAny<string>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns(done);
        writer
            .Setup(w => w.Delete(It.IsAny<Fdw.Services.Descriptions.Abstractions.DescriptionKey>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns(done);
        writer
            .Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns(done);
        writer
            .Setup(w => w.DeleteOwnedBy(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns(done);
        writer
            .Setup(w => w.DeleteOwnedExcept(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<ConfigurationWriteScope>(),
                It.IsAny<CancellationToken>()))
            .Returns(done);
        writer
            .Setup(w => w.DescribeOwned(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Fdw.Services.Descriptions.Abstractions.DescriptionOwner>(),
                It.IsAny<IReadOnlyList<Fdw.Services.Descriptions.OwnedDescription>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns(done);
        return writer.Object;
    }
}
