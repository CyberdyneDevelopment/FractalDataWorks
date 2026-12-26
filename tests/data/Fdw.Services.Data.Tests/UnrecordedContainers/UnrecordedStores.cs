using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Connections;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>
/// The data stores a test of the judgment or the lookup reads (FDW-7988): what the caller sees, and what the system sees, of each store. A read hands out a fresh
/// copy each time, as the configuration provider does.
/// </summary>
internal sealed class UnrecordedStores
{
    private readonly Dictionary<string, Func<DataStoreImplementationConfiguration>> _caller = new(StringComparer.Ordinal);
    private readonly List<SystemStore> _system = [];

    public UnrecordedStores(TestAccessor accessor)
    {
        Accessor = accessor;
        Provider = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        Provider
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, int _, ChildNarrowing narrowing, ConfigurationReadOptions _, CancellationToken _) => Read(name, narrowing));
        Provider
            .Setup(p => p.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, ChildNarrowing narrowing, ConfigurationReadOptions _, CancellationToken _) => ReadListed(id, narrowing));
        Provider
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => AllForTheSystem());
    }

    public TestAccessor Accessor { get; }

    public Mock<IDataStoreConfigurationProvider> Provider { get; }

    /// <summary>Gets whether a read the system made saw the system's own context.</summary>
    public bool SystemReadAsSystem { get; private set; } = true;

    /// <summary>Gets the number of reads made as the system.</summary>
    public int SystemReads { get; private set; }

    public IGenericResult<IDataStoreImplementationConfiguration>? CallerAnswer { get; set; }

    public IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>? ListAnswer { get; set; }

    public void CallerSees(string name, Guid connectionId, params (string Path, string PathValue, string[] Containers)[] paths)
        => _caller[name] = () => Store(name, connectionId, paths);

    /// <summary>A store the system sees. Two calls with one name are two tenants' stores of that name.</summary>
    public void SystemSees(string name, Guid connectionId, params (string Path, string PathValue, string[] Containers)[] paths)
        => _system.Add(new SystemStore(Guid.NewGuid(), () => Store(name, connectionId, paths), IsGone: false));

    /// <summary>A store the system's list holds but that is gone when the system reads it: the read answers the provider's not-found, in the Missing category.</summary>
    public void SystemFindsGone(string name, Guid connectionId)
        => _system.Add(new SystemStore(Guid.NewGuid(), () => Store(name, connectionId), IsGone: true));

    public static DataStoreImplementationConfiguration Store(string name, Guid connectionId, params (string Path, string PathValue, string[] Containers)[] paths) => new()
    {
        Name = name,
        ConnectionId = connectionId,
        Paths = [.. paths.Select(path => new DataPathConfiguration
        {
            Name = path.Path,
            PathValue = path.PathValue,
            Containers = [.. path.Containers.Select(container => new DataContainerConfiguration { Name = container })],
        })],
    };

    private IGenericResult<IDataStoreImplementationConfiguration> Read(string name, ChildNarrowing narrowing)
        => CallerAnswer ?? (_caller.TryGetValue(name, out var make)
            ? Narrowed(make(), narrowing)
            : GenericResult<IDataStoreImplementationConfiguration>.Success(default!));

    // A listed store, which only the system reads.
    private IGenericResult<IDataStoreImplementationConfiguration> ReadListed(Guid id, ChildNarrowing narrowing)
    {
        SystemReadAsSystem &= Accessor.Current is { IsSystemContext: true };
        SystemReads++;
        var listed = _system.Single(store => store.Id == id);
        return listed.IsGone
            ? GenericResult<IDataStoreImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ConfigurationNotFound(NullLogger.Instance, nameof(DataStoreImplementationConfiguration), id.ToString()))
            : Narrowed(listed.Row(), narrowing);
    }

    private IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>> AllForTheSystem()
    {
        SystemReadAsSystem &= Accessor.Current is { IsSystemContext: true };
        return ListAnswer ?? GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success(
            [.. _system.Select(store => (IDataStoreImplementationConfiguration)store.Row())]);
    }

    // A read narrowed on container names keeps the paths and only the containers of those names, compared as the database's usual collation does.
    private static IGenericResult<IDataStoreImplementationConfiguration> Narrowed(DataStoreImplementationConfiguration store, ChildNarrowing narrowing)
    {
        foreach (var path in store.Paths)
            path.Containers = [.. path.Containers.Where(container => narrowing.Values.Contains(container.Name, StringComparer.OrdinalIgnoreCase))];

        return GenericResult<IDataStoreImplementationConfiguration>.Success(store);
    }

    private sealed record SystemStore(Guid Id, Func<DataStoreImplementationConfiguration> Make, bool IsGone)
    {
        public DataStoreImplementationConfiguration Row()
        {
            var row = Make();
            row.Id = Id;
            return row;
        }
    }
}
