using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Reads a pipeline's finished runs from the operational store and the events of the execution tracker (FDW-3864).</summary>
public sealed class PipelineRunHistory : IPipelineRunHistory
{
    private readonly IDataGatewayProvider _dataGateways;
    private readonly IExecutionTracker _tracker;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<PipelineRunHistory> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunHistory"/> class.</summary>
    public PipelineRunHistory(IDataGatewayProvider dataGateways, IExecutionTracker tracker, IHostPipelineRuns pipelineRuns, ILogger<PipelineRunHistory>? logger = null)
    {
        _dataGateways = dataGateways;
        _tracker = tracker;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineRunHistory>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default) =>
        _pipelineRuns.OperationalConnection is { } connection
            ? PipelineRunOutcomeReader.Page(_dataGateways.ByName(DataGatewayNames.HostServices), _tracker, _logger, connection, tenantId, pipelineName, skip, take, cancellationToken)
            : Task.FromResult<Result<IReadOnlyList<PipelineRunOutcome>>>(Failure.From(PipelineFailureRuleLog<PipelineRunHistory>.OperationalConnectionNotNamed(_logger, pipelineName)));
}
