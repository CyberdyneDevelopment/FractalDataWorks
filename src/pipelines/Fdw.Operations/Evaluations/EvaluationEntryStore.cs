using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The entries of rules that fire on entry (FDW-9499; it replaces the in-memory tracker), in ops.EvaluationEntry on the operational store, through the data gateway. An entry is
/// read before it is opened, and read again when an insert fails: a host that lost the race to open it finds it open, and does not fire. A failure that leaves no open entry
/// behind is passed up, so a rule never fires on an entry that was not kept.
/// </summary>
internal sealed class EvaluationEntryStore : IEvaluationEntries
{
    private const string PathName = "ops";
    private const string ContainerName = "EvaluationEntry";
    private const string What = "entries";
    private static readonly string[] LeaveSets = [nameof(EvaluationEntryRow.LeftAt)];

    private readonly IDataGatewayProvider _dataGateways;
    private readonly string? _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationEntryStore"/> class.</summary>
    /// <param name="dataGateways">Supplies the gateway onto the operational store.</param>
    /// <param name="dataStoreName">The operational store, as the host states it.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationEntryStore(IDataGatewayProvider dataGateways, string? dataStoreName, ILogger<EvaluationEntryStore>? logger = null)
    {
        _dataGateways = dataGateways;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EvaluationEntryStore>.Instance;
    }

    // Resolved at the call, not held: the gateway is scoped and this store may outlive the scope it was made in.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    private DataStoreTarget Target => new(_dataStoreName!, PathName, ContainerName);

    /// <inheritdoc/>
    public async Task<IGenericResult<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var open = await Open(key, cancellationToken).ConfigureAwait(false);
        if (open.IsFailure)
        {
            return open.ToNewResult<bool>();
        }

        if (open.Value is not null)
        {
            EvaluationLog.EntryAlreadyOpen(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return GenericResult<bool>.Success(false);
        }

        var row = new EvaluationEntryRow
        {
            Id = Guid.CreateVersion7(),
            TenantId = key.TenantId,
            EvaluationId = key.EvaluationId,
            RuleOrdinal = key.RuleOrdinal,
            SubjectKind = key.SubjectKind,
            SubjectId = key.SubjectId,
            OccurrenceKey = key.OccurrenceKey,
            EnteredAt = at,
        };
        var inserted = await Gateway.Execute<int>(new InsertCommand<EvaluationEntryRow>(row), Target, cancellationToken).ConfigureAwait(false);
        if (inserted.IsSuccess)
        {
            EvaluationLog.EntryEntered(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return GenericResult<bool>.Success(true);
        }

        // The filtered unique index allows one open entry per key: another host that opened it first wins, and this one finds it open.
        var raced = await Open(key, cancellationToken).ConfigureAwait(false);
        if (raced.IsSuccess && raced.Value is not null)
        {
            EvaluationLog.EntryAlreadyOpen(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return GenericResult<bool>.Success(false);
        }

        return GenericResult<bool>.Failure(EvaluationLog.EntryNotKept(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId, inserted.CurrentMessage));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var open = await Open(key, cancellationToken).ConfigureAwait(false);
        if (open.IsFailure || open.Value is not { } row)
        {
            return open;
        }

        row.LeftAt = at;
        var updated = await Gateway.Execute<int>(
            new UpdateCommand<EvaluationEntryRow>(row) { Filter = Equal(nameof(EvaluationEntryRow.Id), row.Id), Sets = LeaveSets }, Target, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return GenericResult.Failure(EvaluationLog.EntryNotKept(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId, updated.CurrentMessage));
        }

        EvaluationLog.EntryLeft(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
        return GenericResult.Success();
    }

    // The open entry of the key, or none. Read by the evaluation's Id, which the index leads with; the rest of the key is matched here.
    private async Task<IGenericResult<EvaluationEntryRow?>> Open(EvaluationEntryKey key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return GenericResult<EvaluationEntryRow?>.Failure(EvaluationLog.EvaluationStoreNotStated(_logger, What));
        }

        var read = await Gateway.Execute<IEnumerable<EvaluationEntryRow>>(
            new QueryCommand<EvaluationEntryRow> { Filter = Equal(nameof(EvaluationEntryRow.EvaluationId), key.EvaluationId) }, Target, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess
            ? GenericResult<EvaluationEntryRow?>.Success((read.Value ?? []).FirstOrDefault(row => row.LeftAt is null && key.Is(row)))
            : GenericResult<EvaluationEntryRow?>.Failure(EvaluationLog.EvaluationStoreNotRead(_logger, What, read.CurrentMessage));
    }

    private static FilterExpression Equal(string property, object value) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value }
    };
}
