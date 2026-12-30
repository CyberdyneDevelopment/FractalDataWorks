using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Pipelines.Loads;

namespace Fdw.Services.Etl.Tests.Pipelines.Loads;

/// <summary>
/// The doubles the load executor tests run against: data sets, data stores and containers that resolve to a connection,
/// transactional connections that record what ran on them, and connection types that list capabilities.
/// </summary>
internal static class LoadTestDoubles
{
    /// <summary>A container of a data store: its name, kind, table path and the connection of its store.</summary>
    internal static IDataContainer Container(
        string name, Guid connectionId, string containerType = "Table", string schema = "dbo", string? database = null)
    {
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.ConnectionId).Returns(connectionId);
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Store).Returns(store.Object);
        var type = new Mock<IContainerType>();
        type.SetupGet(t => t.Name).Returns(containerType);
        var tablePath = new Mock<IPath>();
        var database_ = tablePath.As<IDatabasePath>();
        database_.SetupGet(p => p.ObjectName).Returns(name);
        database_.SetupGet(p => p.Schema).Returns(schema);
        database_.SetupGet(p => p.Database).Returns(database);

        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(name);
        container.SetupGet(c => c.Parent).Returns(path.Object);
        container.SetupGet(c => c.ContainerType).Returns(type.Object);
        container.SetupGet(c => c.Path).Returns(tablePath.Object);
        return container.Object;
    }

    /// <summary>A container that is one file of a data store (FDW-3193): its name, the connection of its store and the path of the file, like "exports/Players.csv".</summary>
    internal static IDataContainer FileContainer(string name, Guid connectionId, string pathValue)
    {
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.ConnectionId).Returns(connectionId);
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Store).Returns(store.Object);
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(name);
        container.SetupGet(c => c.Parent).Returns(path.Object);
        container.SetupGet(c => c.Path).Returns(new StubFilePath(pathValue));
        return container.Object;
    }

    /// <summary>A path that names one file, moved the way a file-system path moves.</summary>
    internal sealed class StubFilePath(string pathValue) : IFilePath
    {
        /// <inheritdoc/>
        public string PathValue => pathValue;

        /// <inheritdoc/>
        public string Domain => "File";

        /// <inheritdoc/>
        public string FileName => pathValue[(pathValue.AsSpan().LastIndexOf('/') + 1)..];

        /// <inheritdoc/>
        public string Extension => System.IO.Path.GetExtension(FileName);

        /// <inheritdoc/>
        public IPath Readdress(string? pathPart, string? namePart)
        {
            var nameAt = pathValue.AsSpan().LastIndexOf('/') + 1;
            return new StubFilePath(
                (string.IsNullOrWhiteSpace(pathPart) ? pathValue[..nameAt] : pathPart.TrimEnd('/') + "/")
                + (string.IsNullOrWhiteSpace(namePart) ? pathValue[nameAt..] : namePart));
        }
    }

    /// <summary>A data set provider that knows the named data sets, each with its sources.</summary>
    internal static Mock<IDataSetConfigurationProvider> DataSetProviderOf(params (string Name, DataSetSourceConfiguration[] Sources)[] sets)
    {
        var provider = new Mock<IDataSetConfigurationProvider>();

        // The load resolver states WithoutFilledMembers now (FDW-10803); answer that overload with the by-name setup below.
        provider
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => provider.Object.Get(name, ct));

        // A data set the test did not define is a failure, as it is from the real provider, never a null result.
        provider
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("data set not found")));
        foreach (var (name, sources) in sets)
        {
            var configuration = new Mock<IDataSetImplementationConfiguration>();
            configuration.SetupGet(c => c.Sources).Returns(sources.ToList());
            provider
                .Setup(p => p.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(configuration.Object));
        }

        return provider;
    }

    /// <summary>A source of a data set: a data store, path and container.</summary>
    internal static DataSetSourceConfiguration Source(string store, string path, string container) =>
        new() { DataStoreName = store, PathValue = path, ContainerName = container };

    /// <summary>A data store provider that knows the given containers.</summary>
    internal static Mock<IDataStoreProvider> DataStoreProviderOf(params (string Store, string Path, string Container, IDataContainer Value)[] containers)
    {
        var provider = new Mock<IDataStoreProvider>();
        provider
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("container not found")));
        foreach (var (store, path, name, value) in containers)
        {
            provider
                .Setup(p => p.Get(store, path, name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataContainer>.Succeeded(value));
        }

        return provider;
    }

    /// <summary>A connection provider that hands out the given connections by id.</summary>
    internal static Mock<IConnectionProvider> ConnectionProviderOf(params (Guid Id, IGenericConnection Connection)[] connections)
    {
        var provider = new Mock<IConnectionProvider>();
        provider
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("connection not found")));
        foreach (var (id, connection) in connections)
        {
            provider
                .Setup(p => p.Get(id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IGenericConnection>.Succeeded(connection));
        }

        return provider;
    }

    /// <summary>A connection type that lists the named command capabilities.</summary>
    internal static IConnectionType ConnectionType(string[] capabilities)
    {
        var type = new Mock<IConnectionType>();
        type.SetupGet(t => t.SupportedCommands).Returns(capabilities.Select(name => (ICommandCapabilityType)CommandCapabilityTypes.ByName(name)).ToList());
        return type.Object;
    }

    /// <summary>The capabilities a full SQL-like connection type lists: its modes, not its data commands.</summary>
    internal static readonly string[] AllCapabilities =
        ["SoftDelete", "UnitOfWork"];

    /// <summary>A connection type resolver that answers per connection id.</summary>
    internal sealed class TypeResolver(Dictionary<Guid, IConnectionType> types) : IConnectionTypeResolver
    {
        public Task<Result<IConnectionType>> ForConnection(Guid connectionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<IConnectionType>>(Result<IConnectionType>.Succeeded(types[connectionId]));
    }

    /// <summary>A transactional connection that appends what happens on it to a shared event list.</summary>
    internal sealed class RecordingConnection
    {
        private readonly List<string> _events;
        private readonly string _name;

        /// <summary>Initializes a new instance of the <see cref="RecordingConnection"/> class.</summary>
        /// <param name="name">The connection's name in the events.</param>
        /// <param name="events">Receives "begin:name", "exec:name:Verb", "commit:name" and "rollback:name" in order.</param>
        /// <param name="failVerb">The verb of the command whose execution fails, or <see langword="null"/> when none does.</param>
        /// <param name="answer">What a command that reports its unmatched keys answers (FDW-4988); a test that sends none leaves it out.</param>
        /// <param name="cancelVerb">The verb of the command whose execution answers cancelled (FDW-6067), or <see langword="null"/> when none does.</param>
        /// <param name="cancelOccurrence">Which execution of <paramref name="cancelVerb"/> answers cancelled, counted from 1; the ones before it succeed.</param>
        internal RecordingConnection(
            string name, List<string> events, string? failVerb = null, Func<IDataCommand, Fdw.Commands.Data.Abstractions.BulkWriteAnswer>? answer = null, string? cancelVerb = null,
            int cancelOccurrence = 1)
        {
            var cancelSeen = 0;
            _name = name;
            _events = events;
            Commands = [];
            Targets = [];

            var transaction = new Mock<IDataConnectionTransaction>();
            transaction
                .Setup(t => t.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, IDataContainer container, CancellationToken token) =>
                {
                    _events.Add($"exec:{_name}:{command.CommandType}");
                    Commands.Add(command);
                    Targets.Add(container.Path.PathValue);
                    if (string.Equals(command.CommandType, cancelVerb, StringComparison.Ordinal) && ++cancelSeen == cancelOccurrence)
                    {
                        return Cancelled.From(new Fdw.Messages.GenericMessage($"{command.CommandType} cancelled"));
                    }

                    return string.Equals(command.CommandType, failVerb, StringComparison.Ordinal)
                        ? Failure.From(new Fdw.Messages.GenericMessage($"{command.CommandType} failed"))
                        : Result<int>.Succeeded(1);
                });
            transaction
                .Setup(t => t.Execute<Fdw.Commands.Data.Abstractions.BulkWriteAnswer>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand command, IDataContainer container, CancellationToken token) =>
                {
                    _events.Add($"answer:{_name}:{command.CommandType}");
                    Commands.Add(command);
                    return answer is null
                        ? Failure.From(new Fdw.Messages.GenericMessage("this test sends no reporting command"))
                        : Result<BulkWriteAnswer>.Succeeded(answer(command));
                });
            transaction
                .Setup(t => t.Commit(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    _events.Add($"commit:{_name}");
                    return Result.Succeeded();
                });
            transaction
                .Setup(t => t.Rollback(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    _events.Add($"rollback:{_name}");
                    return Result.Succeeded();
                });

            var connection = new Mock<ITransactionalDataConnection>();
            connection
                .Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    _events.Add($"begin:{_name}");
                    return Result<IDataConnectionTransaction>.Succeeded(transaction.Object);
                });
            Connection = connection.Object;
        }

        /// <summary>Gets the connection.</summary>
        internal ITransactionalDataConnection Connection { get; }

        /// <summary>Gets the commands executed on it, in order.</summary>
        internal List<IDataCommand> Commands { get; }

        /// <summary>Gets the path value of the container each command ran against, in order.</summary>
        internal List<string> Targets { get; }
    }
}
