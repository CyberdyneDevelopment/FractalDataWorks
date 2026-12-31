using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Answers for the link target kinds that live inside a data store's tree, a path and a container (FDW-8979, FDW-8973).
/// </summary>
/// <remarks>
/// A path and a container are children of a store with no domain provider of their own, so the citation check cannot state where one stands. This reads the stores through
/// the store provider, as the caller, each with its whole aggregate, and asks the kind whether a current store holds the item; the stores that do are then read for their tenant
/// (<see cref="IDataStoreConfigurationProvider.TenantsOf"/>), and the item is there only when one of them is in the organization's tenant. A read that fails is passed up with
/// its own code. The cost is one read of the stores the caller may see for each link to a path or a container.
/// </remarks>
public sealed class DataStoreItemLinkTargetSource : ILinkTargetSource
{
    private readonly IDataStoreConfigurationProvider _stores;
    private readonly ILogger<DataStoreItemLinkTargetSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreItemLinkTargetSource"/> class.</summary>
    /// <param name="stores">Reads the data stores as the caller.</param>
    /// <param name="logger">The logger.</param>
    public DataStoreItemLinkTargetSource(IDataStoreConfigurationProvider stores, ILogger<DataStoreItemLinkTargetSource>? logger = null)
    {
        _stores = stores;
        _logger = logger ?? NullLogger<DataStoreItemLinkTargetSource>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Kinds => [.. DataStoreItemLinkTargetKinds.All().Select(kind => kind.Name)];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Exists(Guid tenantId, Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var kind = DataStoreItemLinkTargetKinds.All().FirstOrDefault(option => string.Equals(option.Name, targetKind, StringComparison.OrdinalIgnoreCase));
        if (kind is null)
        {
            return Failure.From(
                DocumentRecordResultCodes.ByName("DocumentLinkTargetKindUnknown"), _logger,
                ResultDetails.Create("TargetKind", targetKind, "Kinds", string.Join(", ", Kinds)));
        }

        var read = await _stores.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
        {
            return read.PassUp<bool>();
        }

        if (!read.HasSucceeded(out var storesValue) || storesValue is not { } stores)
        {
            return NotChecked(kind.Name, "the store provider answered no stores");
        }

        var holders = stores.Where(store => kind.Holds(store, targetId)).Select(store => store.Id).ToList();
        DataStoreItemLinkTargetLog<DataStoreItemLinkTargetSource>.Checked(_logger, kind.Name, targetId, organizationId, holders.Count);
        if (holders.Count == 0)
        {
            return Result<bool>.Succeeded(false);
        }

        var tenants = await _stores.TenantsOf(holders, cancellationToken).ConfigureAwait(false);
        if (tenants.IsFailure || tenants.IsCancelled)
        {
            return tenants.PassUp<bool>();
        }

        return !tenants.HasSucceeded(out var byStoreValue) || byStoreValue is not { } byStore
            ? NotChecked(kind.Name, "the store provider stated no tenants")
            : Result<bool>.Succeeded(byStore.Values.Any(holder => holder == tenantId));
    }

    [ReturnsResultCodes(90450)]
    private Result<bool> NotChecked(string targetKind, string reason) =>
        Failure.From(
            DocumentRecordResultCodes.ByName("DocumentLinkTargetNotChecked"), _logger, ResultDetails.Create("TargetKind", targetKind, "Reason", reason));
}
