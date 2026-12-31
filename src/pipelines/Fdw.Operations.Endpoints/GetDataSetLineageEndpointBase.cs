using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data.Clients.Models;
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Data.Abstractions;
// DataSetRecord and DataSetSourceConfiguration now in this namespace
// ApiEndpointLog now in this namespace
using Microsoft.Extensions.Logging;
using Fdw.Services.Calculations;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Web.RestEndpoints.Logging;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Operations.Endpoints;

/// <summary>
/// Endpoint to get lineage for a specific DataSet.
/// </summary>
public abstract class GetDataSetLineageEndpointBase : Endpoint<DataSetLineageRequest, DataSetLineageResponse>
{
    private readonly DataSetConfigurationProvider _dataSetProvider;
    private readonly ILogger<GetDataSetLineageEndpointBase> _logger;
    private readonly IPipelineConfigurationProvider _pipelineProvider;
    private readonly ICalculationConfigurationProvider _calculations;

    /// <summary>Initializes a new instance of the <see cref="GetDataSetLineageEndpointBase"/> class.</summary>
    protected GetDataSetLineageEndpointBase(
        DataSetConfigurationProvider dataSetProvider,
        IPipelineConfigurationProvider pipelineProvider,
        ICalculationConfigurationProvider calculations,
        ILogger<GetDataSetLineageEndpointBase> logger)
    {
        _dataSetProvider = dataSetProvider;
        _pipelineProvider = pipelineProvider;
        _calculations = calculations;
        _logger = logger ?? NullLogger<GetDataSetLineageEndpointBase>.Instance;
    }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Get("/dataflow/lineage/{Name}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get DataSet lineage";
            s.Description = "Returns upstream sources and downstream consumers for a specific DataSet.";
        });
    }

    /// <summary>Handles the lineage request by building upstream sources, downstream consumers, and field-level lineage.</summary>
    public override async Task HandleAsync(DataSetLineageRequest req, CancellationToken ct)
    {
        EndpointLog<GetDataSetLineageEndpointBase>.GettingResource(_logger, "DataSet lineage", req.Name);

        var found = await FindDataSet(req.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var dataSet))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (dataSet is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<GetDataSetLineageEndpointBase>.DataSetLineageDataSetNotFound(_logger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var sources = GetSources(dataSet);
        var upstreamSources = BuildUpstreamSources(sources).Concat(BuildGraphSources(dataSet)).ToList();
        var fieldLineage = await BuildFieldLineage(dataSet, sources, ct).ConfigureAwait(false);

        // Who reads each field (API-173). An unreadable relation fails the request: an empty
        // consumer list must mean "nothing reads this field", never "the read broke".
        var consumers = await FieldConsumerScanner.Scan(
            req.Name, [.. fieldLineage.Select(f => f.LogicalField)],
            _dataSetProvider, _calculations, _pipelineProvider, _logger, ct).ConfigureAwait(false);
        if (!consumers.HasSucceeded(out var consumersValue))
        {
            FieldConsumerScanLog<GetDataSetLineageEndpointBase>.ScanFailed(_logger, req.Name);
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(consumers, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        foreach (var field in fieldLineage)
            field.Consumers = consumersValue!.Consumers[field.LogicalField];
        var downstream = await BuildDownstreamConsumers(req.Name, ct).ConfigureAwait(false);
        if (!downstream.HasSucceeded(out var downstreamConsumers) || downstreamConsumers is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(downstream, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new DataSetLineageResponse
        {
            DataSetName = req.Name,
            UpstreamSources = upstreamSources.ToList(),
            DownstreamConsumers = downstreamConsumers.ToList(),
            FieldLineage = fieldLineage.ToList(),
            PipelinesNotFollowed = [.. consumersValue!.PipelinesNotFollowed]
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Finds a DataSet by name.</summary>
    /// <remarks>
    /// The provider knows which store, path and container a DataSet lives in, so none of that is
    /// named here. It also composes the aggregate — sources, and each source's field mappings —
    /// which is why the three separate reads this endpoint used to issue are one call.
    /// </remarks>
    /// <param name="name">The DataSet's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The DataSet, no value when none has the name, or the read's failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<IDataSetImplementationConfiguration>> FindDataSet(string name, CancellationToken ct) =>
        _dataSetProvider.Get(name, ct);

    /// <summary>The DataSet's sources, in priority order.</summary>
    /// <remarks>Ordered here rather than in a query: they arrive on the aggregate already.</remarks>
    protected static IReadOnlyList<DataSetSourceConfiguration> GetSources(IDataSetImplementationConfiguration dataSet) =>
        [.. (dataSet.Sources ?? []).OrderBy(s => s.Priority)];

    /// <summary>Builds upstream source DTOs from source records, classifying source types by their physical location.</summary>
    protected virtual IReadOnlyList<LineageSourceResponse> BuildUpstreamSources(IReadOnlyList<DataSetSourceConfiguration> sources)
    {
        return sources.Select(s =>
        {
            var sourceType = "Unknown";
            var physicalLocation = "";

            if (!string.IsNullOrEmpty(s.ContainerName))
            {
                sourceType = "Database";
                physicalLocation = !string.IsNullOrEmpty(s.PathValue)
                    ? $"{s.PathValue}.{s.ContainerName}"
                    : s.ContainerName;
            }
            else if (!string.IsNullOrEmpty(s.HttpEndpoint))
            {
                sourceType = "REST API";
                physicalLocation = s.HttpEndpoint;
            }
            else if (!string.IsNullOrEmpty(s.FilePath))
            {
                sourceType = "File";
                physicalLocation = s.FilePath;
            }

            return new LineageSourceResponse
            {
                Name = s.SourceName,
                SourceType = sourceType,
                ConnectionName = s.ConnectionName,
                DataStoreName = s.DataStoreName,
                PhysicalLocation = physicalLocation,
                Priority = s.Priority
            };
        }).ToList();
    }

    /// <summary>Builds the upstream sources of a Graph data set (FDW-5296): what its components and stage tools read, and what it only intends to read, the latter marked.</summary>
    /// <remarks>
    /// A Graph has no source list (its <c>Sources</c> are empty by design), so what it reads comes from <see cref="GraphDataSetReads"/>, the one reading lineage and status take of a graph.
    /// Every other kind answers an empty list here and keeps the sources <see cref="BuildUpstreamSources"/> builds. Priority is the position among the Graph's reads.
    /// </remarks>
    protected virtual IReadOnlyList<LineageSourceResponse> BuildGraphSources(IDataSetImplementationConfiguration dataSet)
    {
        if (dataSet is not IGraphDataSetConfiguration graph)
        {
            return [];
        }

        return [.. GraphDataSetReads.Of(graph).Select((read, position) => new LineageSourceResponse
        {
            Name = read.Name,
            SourceType = string.Equals(read.Kind, GraphDataSetReadKinds.DataSet, StringComparison.Ordinal) ? GraphDataSetReadKinds.DataSet : "Database",
            DataStoreName = read.DataStoreName,
            PhysicalLocation = string.Equals(read.Kind, GraphDataSetReadKinds.Container, StringComparison.Ordinal) ? string.Join('.', read.Parents.Skip(1).Append(read.Name)) : null,
            Priority = position,
            IsIntended = read.IsIntended ? true : null,
        })];
    }

    /// <summary>Builds field-level lineage: one row for each field of the data set, with the sources that map it.</summary>
    /// <remarks>
    /// Why the rows start from the data set's fields (FDW-2186): a field no source maps is still a field, and things read it; a row made only
    /// from a mapping would leave it out, and with it its consumers. A mapping of a logical field the data set does not state keeps its own row.
    /// </remarks>
    protected virtual async Task<IReadOnlyList<FieldLineageResponse>> BuildFieldLineage(
        IDataSetImplementationConfiguration dataSet, IReadOnlyList<DataSetSourceConfiguration> sources, CancellationToken ct)
    {
        var fieldLineage = new List<FieldLineageResponse>(
            dataSet.Fields.Where(field => !field.IsDeleted).OrderBy(field => field.Ordinal).Select(field => new FieldLineageResponse { LogicalField = field.Name, Sources = [] }));

        foreach (var source in sources)
        {
            // The provider composed these onto the source; a query here would re-read what the
            // aggregate already carries, against a container this endpoint would have to name.
            var mappings = source.Mappings ?? [];

            foreach (var mapping in mappings)
            {
                var existingField = fieldLineage.FirstOrDefault(f =>
                    f.LogicalField.Equals(mapping.LogicalFieldName, StringComparison.OrdinalIgnoreCase));

                if (existingField == null)
                {
                    existingField = new FieldLineageResponse
                    {
                        LogicalField = mapping.LogicalFieldName,
                        Sources = []
                    };
                    fieldLineage.Add(existingField);
                }

                existingField.Sources.Add(new FieldSourceMappingResponse
                {
                    SourceName = source.SourceName,
                    PhysicalField = mapping.PhysicalFieldName ?? string.Empty
                });
            }
        }

        return fieldLineage;
    }

    /// <summary>Identifies downstream consumers by finding pipelines that reference this DataSet.</summary>
    /// <param name="dataSetName">The DataSet's name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The consumers, or the failure of the pipelines' read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual async Task<Result<IReadOnlyList<LineageConsumerResponse>>> BuildDownstreamConsumers(string dataSetName, CancellationToken ct)
    {
        var downstreamConsumers = new List<LineageConsumerResponse>();

        var read = await PipelineLineageLoader.Read(_pipelineProvider, _logger, ct).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Caused(ApiEndpointLog<GetDataSetLineageEndpointBase>.PipelineAggregateComposeFailed(_logger, "(all)", read.CurrentMessage!)).PassUp<IReadOnlyList<LineageConsumerResponse>>();
        }

        if (!read.HasSucceeded(out var pipelines) || pipelines is null)
        {
            return read.PassUp<IReadOnlyList<LineageConsumerResponse>>();
        }

        var pipelinesAsSource = pipelines
            .Where(p => p.DataSetsRead.Contains(dataSetName, StringComparer.OrdinalIgnoreCase))
            .ToList();
        var pipelinesAsDest = pipelines
            .Where(p => p.DataSetsWritten.Contains(dataSetName, StringComparer.OrdinalIgnoreCase))
            .ToList();

        foreach (var pipeline in pipelinesAsSource)
        {
            downstreamConsumers.Add(new LineageConsumerResponse
            {
                Name = pipeline.Name,
                ConsumerType = $"Pipeline ({pipeline.Implementation})"
            });
        }

        foreach (var pipeline in pipelinesAsDest.Where(p => !pipelinesAsSource.Any(ps =>
            ps.Id == p.Id)))
        {
            downstreamConsumers.Add(new LineageConsumerResponse
            {
                Name = pipeline.Name,
                ConsumerType = $"Pipeline Producer ({pipeline.Implementation})"
            });
        }

        return Result<IReadOnlyList<LineageConsumerResponse>>.Succeeded(downstreamConsumers);
    }
}
