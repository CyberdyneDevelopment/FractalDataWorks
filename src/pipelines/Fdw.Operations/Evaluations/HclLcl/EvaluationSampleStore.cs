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

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The samples of HCL-LCL evaluations (FDW-9501), in ops.EvaluationSample on the operational store, through the data gateway. Every read and every removal states the
/// tenant, the evaluation, the subject and the fact of its series: the operational store has no row security, so the store keeps to the series it is given.
/// </summary>
internal sealed class EvaluationSampleStore : IEvaluationSamples
{
    private const string PathName = "ops";
    private const string ContainerName = "EvaluationSample";
    private const string What = "samples";

    private readonly IDataGatewayProvider _dataGateways;
    private readonly string? _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationSampleStore"/> class.</summary>
    /// <param name="dataGateways">Supplies the gateway onto the operational store.</param>
    /// <param name="dataStoreName">The operational store, as the host states it.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationSampleStore(IDataGatewayProvider dataGateways, string? dataStoreName, ILogger<EvaluationSampleStore>? logger = null)
    {
        _dataGateways = dataGateways;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EvaluationSampleStore>.Instance;
    }

    // Resolved at the call, not held: the gateway is scoped and this store may outlive the scope it was made in.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    private DataStoreTarget Target => new(_dataStoreName!, PathName, ContainerName);

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<double>>> Newest(EvaluationSampleSeries series, int take, CancellationToken cancellationToken = default)
    {
        var read = await Read(series, 0, take, cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.ToNewResult<IReadOnlyList<double>>()
            : GenericResult<IReadOnlyList<double>>.Success([.. read.Value!.Select(row => row.Value)]);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Keep(EvaluationSample sample, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return GenericResult.Failure(EvaluationLog.EvaluationStoreNotStated(_logger, What));
        }

        var row = new EvaluationSampleRow
        {
            Id = Guid.CreateVersion7(),
            TenantId = sample.Series.TenantId,
            EvaluationId = sample.Series.EvaluationId,
            SubjectKind = sample.Series.SubjectKind,
            SubjectId = sample.Series.SubjectId,
            Fact = sample.Series.Fact,
            Value = sample.Value,
            MeasuredAt = sample.MeasuredAt,
            RunId = sample.RunId,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var written = await Gateway.Execute<int>(new InsertCommand<EvaluationSampleRow>(row), Target, cancellationToken).ConfigureAwait(false);
        return written.IsFailure
            ? GenericResult.Failure(EvaluationLog.SampleNotKept(_logger, sample.Series.EvaluationId, sample.Series.SubjectKind, sample.Series.SubjectId, sample.Series.Fact, written.CurrentMessage))
            : GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Trim(EvaluationSampleSeries series, int keep, CancellationToken cancellationToken = default)
    {
        var past = await Read(series, keep, null, cancellationToken).ConfigureAwait(false);
        if (past.IsFailure || past.Value is not { Count: > 0 } rows)
        {
            return past;
        }

        var removed = await Gateway.Execute<int>(
            new DeleteCommand
            {
                Filter = new FilterExpression
                {
                    Root = new FilterCondition { PropertyName = nameof(EvaluationSampleRow.Id), Operator = FilterOperators.ByName("In"), Value = rows.Select(row => row.Id).ToList() },
                },
            }, Target, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return GenericResult.Failure(EvaluationLog.SamplesNotTrimmed(_logger, series.EvaluationId, series.SubjectKind, series.SubjectId, series.Fact, keep, removed.CurrentMessage));
        }

        EvaluationLog.SamplesTrimmed(_logger, series.EvaluationId, series.SubjectKind, series.SubjectId, series.Fact, rows.Count);
        return GenericResult.Success();
    }

    // The rows of a series, newest first, past the first skip; every one past it when take is none.
    private async Task<IGenericResult<IReadOnlyList<EvaluationSampleRow>>> Read(EvaluationSampleSeries series, int skip, int? take, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return GenericResult<IReadOnlyList<EvaluationSampleRow>>.Failure(EvaluationLog.EvaluationStoreNotStated(_logger, What));
        }

        var read = await Gateway.Execute<IEnumerable<EvaluationSampleRow>>(
            new QueryCommand<EvaluationSampleRow>
            {
                Filter = Of(series),
                Ordering = new OrderingExpression
                {
                    OrderedFields = [new OrderedField { PropertyName = nameof(EvaluationSampleRow.MeasuredAt), Direction = SortDirections.Descending }],
                },
                Paging = new PagingExpression { Skip = skip, Take = take },
            }, Target, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return GenericResult<IReadOnlyList<EvaluationSampleRow>>.Failure(EvaluationLog.EvaluationStoreNotRead(_logger, What, read.CurrentMessage));
        }

        return GenericResult<IReadOnlyList<EvaluationSampleRow>>.Success([.. read.Value ?? []]);
    }

    private static FilterExpression Of(EvaluationSampleSeries series)
    {
        var equal = FilterOperators.ByName("Equal");
        return new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = nameof(EvaluationSampleRow.TenantId), Operator = equal, Value = series.TenantId },
                    new FilterCondition { PropertyName = nameof(EvaluationSampleRow.EvaluationId), Operator = equal, Value = series.EvaluationId },
                    new FilterCondition { PropertyName = nameof(EvaluationSampleRow.SubjectKind), Operator = equal, Value = series.SubjectKind },
                    new FilterCondition { PropertyName = nameof(EvaluationSampleRow.SubjectId), Operator = equal, Value = series.SubjectId },
                    new FilterCondition { PropertyName = nameof(EvaluationSampleRow.Fact), Operator = equal, Value = series.Fact },
                ],
            },
        };
    }
}
