using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>Reads the tenant column of a pipeline's current row (<see cref="IPipelineTenants"/>).</summary>
/// <remarks>
/// The read goes through the caller's own view of the configuration store, so a pipeline the caller cannot see answers as one that is not there, and nothing is
/// guessed for it. Only the pipeline domain's table is read, by the generic row reader, as the other domains' own-column reads do.
/// </remarks>
public sealed class PipelineTenants : IPipelineTenants
{
    private static readonly string[] ByRowId = ["RowId"];

    private readonly ConfigurationRowReader _pipelines;
    private readonly ILogger<PipelineTenants> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineTenants"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The configuration connection the pipeline rows live on.</param>
    /// <param name="logger">The logger.</param>
    public PipelineTenants(IConfigurationGatewayProvider gateways, string dataStoreName, ILogger<PipelineTenants>? logger = null)
    {
        _logger = logger ?? NullLogger<PipelineTenants>.Instance;
        _pipelines = new ConfigurationRowReader(gateways, dataStoreName, "pipe", "Pipeline", _logger.ForOwner<ConfigurationRowReader>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Of(Guid pipelineId, CancellationToken cancellationToken = default)
    {
        var asked = await _pipelines.Page(
            new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = pipelineId }, ByRowId, 0, 1, true, cancellationToken)
            .ConfigureAwait(false);
        if (!asked.HasSucceeded(out var askedValue))
        {
            return asked.PassUp<Guid>();
        }

        if (askedValue!.SingleOrDefault() is not { } row)
        {
            return Failure.From(PipelineTenantsLog<PipelineTenants>.PipelineNotFound(_logger, pipelineId));
        }

        try
        {
            return row.Identifier("TenantId") is { } tenant
                ? Result<Guid>.Succeeded(tenant)
                : Failure.From(PipelineTenantsLog<PipelineTenants>.PipelineStatesNoTenant(_logger, pipelineId));
        }
        catch (InvalidOperationException unreadable)
        {
            return Failure.From(PipelineTenantsLog<PipelineTenants>.PipelineTenantUnreadable(_logger, pipelineId, unreadable.Message));
        }
    }
}
