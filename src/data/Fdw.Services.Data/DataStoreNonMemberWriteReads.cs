using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data;

/// <summary>
/// The setting for writes by non-members of an owner, as one read of many items asks for it (FDW-8015): read once for each tenant among the items,
/// and only when the decision of one of them asks.
/// </summary>
/// <param name="setting">Reads the setting for a tenant.</param>
internal sealed class DataStoreNonMemberWriteReads(DataStoreNonMemberWriteSetting setting)
{
    private readonly Dictionary<Guid, Result<IDataStoreNonMemberWrite>> _read = [];

    /// <summary>Gets whether a read of the setting failed, so a failed decision is never answered as "may not".</summary>
    internal bool Failed { get; private set; }

    /// <summary>What applies in a tenant.</summary>
    /// <param name="tenantId">The tenant of the owner.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The value that applies; a failure when it cannot be read or is none of the choices.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IDataStoreNonMemberWrite>> For(Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (_read.TryGetValue(tenantId, out var known)) return known;

        var read = await setting.For(tenantId, cancellationToken).ConfigureAwait(false);
        Failed |= read.IsFailure;
        _read[tenantId] = read;
        return read;
    }
}
