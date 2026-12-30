using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Services.Data;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Returns the schema information for a connection. If no schema has been discovered yet,
/// discovers it on-demand and persists the results before returning.
/// </summary>
public abstract class GetConnectionSchemaEndpointBase : Endpoint<ConnectionSchemaRequest, SchemaInformationDto>
{
    private readonly ISchemaInformationService _schemaService;

    /// <summary>
    /// Initializes a new instance of <see cref="GetConnectionSchemaEndpointBase"/>.
    /// </summary>
    protected GetConnectionSchemaEndpointBase(ISchemaInformationService schemaService)
    {
        _schemaService = schemaService;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/connections/{Name}/schema");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("connections:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get connection schema";
            s.Description = "Returns the discovered schema (DataStore, paths, containers, fields) for a connection. Discovers on first access if not yet cached.";
        });
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override in concrete endpoints for additional configuration (Tags, etc.).
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(ConnectionSchemaRequest req, CancellationToken ct)
    {
        // The discovery's choices come from the request (FDW-3823); one left out is refused, naming it, before anything is read.
        var options = DataStoreDiscoveryChoices.FromRequest(
            req.ExcludedSchemas, req.IncludeOnlySchemas, req.DiscoverViews, req.DiscoverIndexes, req.DiscoverForeignKeys, req.DiscoverDescriptions,
            req.Name, Logger.ForOwner<GetConnectionSchemaEndpointBase>());
        if (!options.HasSucceeded(out var optionsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(options, HttpContext)).ConfigureAwait(false);
            return;
        }

        var result = await _schemaService.GetSchema(req.Name, optionsValue!, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (resultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConnectionsAnswerLog<GetConnectionSchemaEndpointBase>.GetConnectionSchemaConnectionschemaNotFound(Logger.ForOwner<GetConnectionSchemaEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(SchemaInformationDto.FromSchema(resultValue), ct).ConfigureAwait(false);
    }
}
