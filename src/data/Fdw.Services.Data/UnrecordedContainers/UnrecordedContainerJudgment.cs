using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Data.DataStores;

namespace Fdw.Services.Data;

/// <summary>
/// The default <see cref="IUnrecordedContainerJudgment"/> (FDW-7988): the setting, then what the caller sees of the store and its path, then whether the table
/// is recorded anywhere the caller cannot see.
/// </summary>
/// <remarks>
/// "Not recorded" and "recorded but hidden from the caller" are different answers. A table is recorded when a current container of its name, compared without
/// regard to case, is under a path with the same path value in this store, or in another store on the same connection. That read is made with system elevation
/// to answer yes or no, so another spelling, a second path to the same schema or a second store on the same connection is never a way around a hidden container.
/// A second connection to the same database is not compared. A read that broke is returned as it is, never read as "not recorded".
/// </remarks>
internal sealed class UnrecordedContainerJudgment : IUnrecordedContainerJudgment
{
    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IUnrecordedContainerPolicy? _policy;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<UnrecordedContainerJudgment> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnrecordedContainerJudgment"/> class.</summary>
    /// <param name="stores">Reads the stores' records.</param>
    /// <param name="policy">Reads the setting; null on a host without the settings service type, where the judgment fails with a coded message.</param>
    /// <param name="accessor">The caller's context: whose tenant the setting is read for, and the context the elevation restores.</param>
    /// <param name="logger">The logger.</param>
    internal UnrecordedContainerJudgment(
        IDataStoreConfigurationProvider stores, IUnrecordedContainerPolicy? policy, IAuthenticationContextAccessor accessor, ILogger<UnrecordedContainerJudgment>? logger)
    {
        _stores = stores;
        _policy = policy;
        _accessor = accessor;
        _logger = logger ?? NullLogger<UnrecordedContainerJudgment>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<UnrecordedContainerStanding>> Judge(
        string dataStoreName, string pathName, string containerName, CancellationToken cancellationToken = default)
    {
        if (_policy is null)
            return Failure.From(UnrecordedContainerLog<UnrecordedContainerJudgment>.PolicyMissing(_logger, containerName, dataStoreName));

        var allows = await _policy.Allows(_accessor.Current?.ActiveTenantId, cancellationToken).ConfigureAwait(false);
        if (!allows.HasSucceeded(out var allowsValue))
            return allows.PassUp<UnrecordedContainerStanding>();

        if (!allowsValue)
        {
            UnrecordedContainerLog<UnrecordedContainerJudgment>.RefusedBySetting(_logger, containerName, pathName, dataStoreName, UnrecordedContainerOption.UnrecordedContainersInRuns);
            return Judged(containerName, pathName, dataStoreName, UnrecordedContainerStanding.Refused(
                $"container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' is not visible to the caller, and the setting '{UnrecordedContainerOption.UnrecordedContainersInRuns}' keeps a run to recorded containers"));
        }

        return await Seen(dataStoreName, pathName, containerName, cancellationToken).ConfigureAwait(false);
    }

    // What the caller sees of the store and the path, then whether the table is recorded where the caller cannot see it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<UnrecordedContainerStanding>> Seen(
        string dataStoreName, string pathName, string containerName, CancellationToken cancellationToken)
    {
        var seen = (await _stores.Get(dataStoreName, ConfigurationLevels.WholeAggregate, Narrowed(containerName), ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
        if (seen.IsCancelled) return seen.PassUp<UnrecordedContainerStanding>();

        if (!seen.HasSucceeded(out var store))
            return Broke(seen, cancellationToken);

        if (store is null)
            return Judged(containerName, pathName, dataStoreName, UnrecordedContainerStanding.Refused($"data store '{dataStoreName}' is not visible to the caller"));

        var path = store.Paths.FirstOrDefault(candidate => string.Equals(candidate.Name, pathName, StringComparison.Ordinal));
        if (path is null)
            return Judged(containerName, pathName, dataStoreName, UnrecordedContainerStanding.Refused($"path '{pathName}' of data store '{dataStoreName}' is not visible to the caller"));

        if (Holds(path, containerName))
            return Judged(containerName, pathName, dataStoreName, Hidden(dataStoreName, pathName, containerName));

        var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, _logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<UnrecordedContainerStanding>();

        var recorded = await RecordedOnConnection(connectionIdValue, path.PathValue, containerName, cancellationToken).ConfigureAwait(false);
        if (!recorded.HasSucceeded(out var recordedValue))
            return recorded.PassUp<UnrecordedContainerStanding>();

        return Judged(containerName, pathName, dataStoreName, recordedValue
            ? Hidden(dataStoreName, pathName, containerName)
            : UnrecordedContainerStanding.NotRecorded(path.PathValue));
    }

    // Whether any store on the connection records the table, read as the system to answer yes or no: what the read finds reaches no one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> RecordedOnConnection(Guid connectionId, string pathValue, string containerName, CancellationToken cancellationToken)
    {
        using (new SystemAuthenticationContextScope(_accessor))
        {
            var stores = await _stores.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (stores.IsCancelled) return stores.PassUp<bool>();

            if (!stores.HasSucceeded(out var storesValue) || storesValue is not { } all)
                return Broke(stores, cancellationToken).PassUp<bool>();

            // By Id: two tenants may use one store name (FDW-10875).
            foreach (var id in all.Where(store => store.ConnectionId == connectionId).Select(store => store.Id))
            {
                var read = await _stores.Get(id, ConfigurationLevels.WholeAggregate, Narrowed(containerName), ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
                if (read.IsCancelled) return read.PassUp<bool>();

                if (read.IsFailure && !FailureCategory.IsMissing(read))
                    return Broke(read, cancellationToken).PassUp<bool>();

                // A store the system's read answers as not there holds nothing; only a read that succeeded is looked into.
                if (read.HasSucceeded(out var readValue) && readValue is { } store
                    && store.Paths.Any(path => string.Equals(path.PathValue, pathValue, StringComparison.OrdinalIgnoreCase) && Holds(path, containerName)))
                    return Result<bool>.Succeeded(true);
            }

            return Result<bool>.Succeeded(false);
        }
    }

    private static bool Holds(DataPathConfiguration path, string containerName)
        => path.Containers.Any(container => string.Equals(container.Name, containerName, StringComparison.OrdinalIgnoreCase));

    private static ChildNarrowing Narrowed(string containerName)
        => new(typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name), [containerName]);

    // The words the start check has always used for a container the caller cannot see.
    private static UnrecordedContainerStanding Hidden(string dataStoreName, string pathName, string containerName)
        => UnrecordedContainerStanding.Refused($"container '{containerName}' in path '{pathName}' of data store '{dataStoreName}' is not visible to the caller");

    [ReturnsResultCodes]
    private Result<UnrecordedContainerStanding> Judged(string containerName, string pathName, string dataStoreName, UnrecordedContainerStanding standing)
    {
        UnrecordedContainerLog<UnrecordedContainerJudgment>.Judged(_logger, containerName, pathName, dataStoreName, standing.Refusal is { } refusal ? refusal : "not recorded");
        return Result<UnrecordedContainerStanding>.Succeeded(standing);
    }

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private static Result<UnrecordedContainerStanding> Broke<T>(Result<T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return read.PassUp<UnrecordedContainerStanding>();
    }
}
