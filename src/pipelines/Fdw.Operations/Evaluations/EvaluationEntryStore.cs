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
    private readonly ILogger<EvaluationEntryStore> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var open = await Open(key, cancellationToken).ConfigureAwait(false);
        if (open.IsCancelled || open.IsFailure)
        {
            return open.PassUp<bool>();
        }

        if (open.HasSucceeded(out var openValue) && openValue is not null)
        {
            EvaluationLog<EvaluationEntryStore>.EntryAlreadyOpen(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return Result<bool>.Succeeded(false);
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
            EvaluationLog<EvaluationEntryStore>.EntryEntered(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return Result<bool>.Succeeded(true);
        }

        if (inserted.IsCancelled)
            return inserted.PassUp<bool>();

        // The filtered unique index allows one open entry per key: another host that opened it first wins, and this one finds it open.
        var raced = await Open(key, cancellationToken).ConfigureAwait(false);
        if (raced.IsCancelled)
            return raced.PassUp<bool>();

        if (raced.HasSucceeded(out var racedValue) && racedValue is not null)
        {
            EvaluationLog<EvaluationEntryStore>.EntryAlreadyOpen(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
            return Result<bool>.Succeeded(false);
        }

        return Failure.From(EvaluationLog<EvaluationEntryStore>.EntryNotKept(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId, inserted.CurrentMessage));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var open = await Open(key, cancellationToken).ConfigureAwait(false);
        if (!open.HasSucceeded(out var openValue))
        {
            return open.PassUp();
        }

        // Nothing is open at the key, so there is nothing to leave.
        if (openValue is not { } row)
        {
            return Result.Succeeded();
        }

        row.LeftAt = at;
        var updated = await Gateway.Execute<int>(
            new UpdateCommand<EvaluationEntryRow>(row) { Filter = Equal(nameof(EvaluationEntryRow.Id), row.Id), Sets = LeaveSets }, Target, cancellationToken).ConfigureAwait(false);
        if (updated.IsCancelled)
        {
            return updated.WithoutValue();
        }

        if (updated.IsFailure)
        {
            return updated.Caused(EvaluationLog<EvaluationEntryStore>.EntryNotKept(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId, updated.CurrentMessage)).PassUp();
        }

        EvaluationLog<EvaluationEntryStore>.EntryLeft(_logger, key.EvaluationName, key.RuleOrdinal, key.SubjectKind, key.SubjectId);
        return Result.Succeeded();
    }

    // The open entry of the key, or none. Read by the evaluation's Id, which the index leads with; the rest of the key is matched here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EvaluationEntryRow?>> Open(EvaluationEntryKey key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return Failure.From(EvaluationLog<EvaluationEntryStore>.EvaluationStoreNotStated(_logger, What));
        }

        var read = await Gateway.Execute<IEnumerable<EvaluationEntryRow>>(
            new QueryCommand<EvaluationEntryRow> { Filter = Equal(nameof(EvaluationEntryRow.EvaluationId), key.EvaluationId) }, Target, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<EvaluationEntryRow?>();
        }

        if (read.IsNone)
            return Result<EvaluationEntryRow?>.NoValue();

        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.Caused(EvaluationLog<EvaluationEntryStore>.EvaluationStoreNotRead(_logger, What, read.CurrentMessage)).PassUp<EvaluationEntryRow?>();

        // No open entry of the key is a None, never a success holding null.
        return readValue.FirstOrDefault(row => row.LeftAt is null && key.Is(row)) is { } open
            ? Result<EvaluationEntryRow?>.Succeeded(open)
            : Result<EvaluationEntryRow?>.NoValue();
    }

    private static FilterExpression Equal(string property, object value) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value }
    };
}
