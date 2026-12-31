using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Data;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Escalation;

/// <summary>
/// The rows of ops.EscalationAlert, read and written through the data gateway (FDW-3863), in the store the host names for its operational data.
/// </summary>
/// <remarks>
/// Why the store is a constructor value that may be null: every host registers Operations as part of its bootstrap, including hosts that never keep an alert. A host that names
/// no store is not misconfigured for that; each call reports it instead.
/// </remarks>
internal sealed class EscalationAlertStore : IEscalationAlertStore
{
    private const string PathName = "ops";
    private const string ContainerName = "EscalationAlert";

    private readonly IDataGatewayProvider _dataGateways;
    private readonly string? _dataStoreName;
    private readonly ILogger<EscalationAlertStore> _logger;

    public EscalationAlertStore(IDataGatewayProvider dataGateways, string? dataStoreName, ILogger<EscalationAlertStore>? logger = null)
    {
        _dataGateways = dataGateways;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EscalationAlertStore>.Instance;
    }

    // Resolved at the call, not held: the gateway is scoped and this store may outlive the scope it was made in.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    private bool StoreIsNamed => !string.IsNullOrWhiteSpace(_dataStoreName);

    private DataStoreTarget Target => new(_dataStoreName!, PathName, ContainerName);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Add(EscalationAlertRow alert, CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
        {
            return Failure.From(EscalationAlertLog<EscalationAlertStore>.StoreNotNamed(_logger));
        }

        var inserted = await Gateway.Execute<int>(new InsertCommand<EscalationAlertRow>(alert), Target, cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
        {
            return inserted.WithoutValue();
        }

        return inserted.HasSucceeded(out _) ? Result.Succeeded() : inserted.Caused(EscalationAlertLog<EscalationAlertStore>.AlertNotKept(_logger, alert.Id, inserted.CurrentMessage)).PassUp();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Update(EscalationAlertRow alert, IReadOnlyList<string> sets, CancellationToken cancellationToken = default)
    {
        if (!StoreIsNamed)
        {
            return Failure.From(EscalationAlertLog<EscalationAlertStore>.StoreNotNamed(_logger));
        }

        var updated = await Gateway.Execute<int>(new UpdateCommand<EscalationAlertRow>(alert) { Filter = IdIs(alert.Id), Sets = sets }, Target, cancellationToken).ConfigureAwait(false);
        if (updated.IsCancelled)
        {
            return updated.WithoutValue();
        }

        return updated.HasSucceeded(out _) ? Result.Succeeded() : updated.Caused(EscalationAlertLog<EscalationAlertStore>.AlertNotKept(_logger, alert.Id, updated.CurrentMessage)).PassUp();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EscalationAlertRow?>> Find(Guid id, CancellationToken cancellationToken = default)
    {
        var found = await Read(new QueryCommand<EscalationAlertRow> { Filter = IdIs(id) }, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is null
            ? found.PassUp<EscalationAlertRow?>()
            : foundValue.Count > 0 ? Result<EscalationAlertRow?>.Succeeded(foundValue[0]) : Result<EscalationAlertRow?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EscalationAlertRow>>> OfEvaluation(
        Guid tenantId, string subjectKind, string subjectName, string evaluationName, CancellationToken cancellationToken = default)
    {
        var found = await Read(new QueryCommand<EscalationAlertRow> { Filter = Equal("EvaluationName", evaluationName) }, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is null
            ? found
            : Result<IReadOnlyList<EscalationAlertRow>>.Succeeded([.. foundValue
                    .Where(row => row.TenantId == tenantId
                        && string.Equals(row.SubjectKind, subjectKind, StringComparison.Ordinal)
                        && string.Equals(row.SubjectName, subjectName, StringComparison.Ordinal))
                    .OrderByDescending(row => row.FiredAt)]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EscalationAlertRow>>> List(string? state, CancellationToken cancellationToken = default)
    {
        var command = state is null ? new QueryCommand<EscalationAlertRow>() : new QueryCommand<EscalationAlertRow> { Filter = Equal("State", state) };
        var found = await Read(command, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is null
            ? found
            : Result<IReadOnlyList<EscalationAlertRow>>.Succeeded([.. foundValue.OrderByDescending(row => row.FiredAt)]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EscalationAlertRow>>> Read(QueryCommand<EscalationAlertRow> command, CancellationToken cancellationToken)
    {
        if (!StoreIsNamed)
        {
            return Failure.From(EscalationAlertLog<EscalationAlertStore>.StoreNotNamed(_logger));
        }

        var result = await Gateway.Execute<IEnumerable<EscalationAlertRow>>(command, Target, cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled)
        {
            return result.PassUp<IReadOnlyList<EscalationAlertRow>>();
        }

        return result.HasSucceeded(out var resultValue) && resultValue is not null
            ? Result<IReadOnlyList<EscalationAlertRow>>.Succeeded([.. resultValue])
            : result.Caused(EscalationAlertLog<EscalationAlertStore>.AlertsNotRead(_logger, result.CurrentMessage)).PassUp<IReadOnlyList<EscalationAlertRow>>();
    }

    private static FilterExpression IdIs(Guid id) => Equal("Id", id);

    private static FilterExpression Equal(string property, object value) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value }
    };
}
