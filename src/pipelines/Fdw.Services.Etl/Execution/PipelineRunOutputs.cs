using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What a run gave back (FDW-6136): the rows of <c>etl.PipelineRunOutput</c> in the operational store, one for each output the run's pipeline declares. Written once, when the run ends successfully; read by
/// the pipeline that started the run and waited. OpsDb has no row-level security, so every read and write checks the caller's tenant first (FDW-10434), and every read filters by it.
/// </summary>
public sealed class PipelineRunOutputs : IPipelineRunOutputs
{
    private const string PathName = "etl";
    private const string ContainerName = "PipelineRunOutput";

    private readonly IDataGatewayProvider _gateways;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly RunTenantReach _reach;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunOutputs"/> class.</summary>
    /// <param name="gateways">Gives the data gateway the operational store is reached through.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunOutputs(IDataGatewayProvider gateways, IHostPipelineRuns pipelineRuns, RunTenantReach reach, ILogger<PipelineRunOutputs>? logger = null)
    {
        _gateways = gateways;
        _pipelineRuns = pipelineRuns;
        _reach = reach;
        _logger = logger ?? NullLogger<PipelineRunOutputs>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Record(Guid executionId, Guid tenantId, Guid? personId, IReadOnlyList<PipelineOutputValue> outputs, CancellationToken cancellationToken = default)
    {
        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return GenericResult.Failure(PipelineOutputLog.NotWritten(_logger, executionId, "the operational store is not named"));
        }

        var reached = await _reach.ToChange(tenantId, "the write of a run's outputs", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return reached;
        }

        var gateway = _gateways.ByName(DataGatewayNames.HostServices);
        foreach (var output in outputs)
        {
            var inserted = await gateway.Execute<int>(
                Insert.Into<EtlPipelineRunOutputRecord>(ContainerName).DataStore(store).Path(PathName)
                    .Value(new EtlPipelineRunOutputRecord { ExecutionId = executionId, TenantId = tenantId, PersonId = personId, Name = output.Name, DataType = output.DataType, ValueText = output.Text }),
                cancellationToken).ConfigureAwait(false);
            if (inserted.IsFailure)
            {
                return GenericResult.Failure(PipelineOutputLog.NotWritten(_logger, executionId, LoadFailureText.Of(inserted)));
            }
        }

        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<PipelineOutputValue>>> Read(Guid executionId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return GenericResult<IReadOnlyList<PipelineOutputValue>>.Failure(PipelineOutputLog.NotRead(_logger, executionId, "the operational store is not named"));
        }

        var reached = await _reach.ToRead(tenantId, "the read of a run's outputs", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return reached.ToNewResult<IReadOnlyList<PipelineOutputValue>>();
        }

        var read = await _gateways.ByName(DataGatewayNames.HostServices).Execute<IEnumerable<EtlPipelineRunOutputRecord>>(
            Query.From<EtlPipelineRunOutputRecord>(store, PathName, ContainerName)
                .Where(r => r.ExecutionId).Equal(executionId)
                .Where(r => r.TenantId).Equal(tenantId)
                .Build(),
            cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is null
            ? GenericResult<IReadOnlyList<PipelineOutputValue>>.Failure(PipelineOutputLog.NotRead(_logger, executionId, LoadFailureText.Of(read)))
            : GenericResult<IReadOnlyList<PipelineOutputValue>>.Success([.. read.Value.Select(row => new PipelineOutputValue(row.Name, row.DataType, row.ValueText))]);
    }
}
