using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Lists the transformations attached to a field mapping, in chain order (FDW-846):
/// <c>GET /field-mappings/{FieldMappingId}/transformations</c>.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class ListFieldMappingTransformationsEndpointBase : CrudListEndpointBase<FieldMappingTransformationPayload>
{
    private readonly TransformationConfigurationProvider _transformations;
    private readonly IConfigurationGatewayProvider _configurationGateways;

    /// <summary>Initializes a new instance of the <see cref="ListFieldMappingTransformationsEndpointBase"/> class.</summary>
    /// <remarks>
    /// The attachments are configuration rows in the transformation store the host declared, so they are read through
    /// that store's configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected ListFieldMappingTransformationsEndpointBase(ILogger<ListFieldMappingTransformationsEndpointBase> logger,
        IConfigurationGatewayProvider configurationGateways, TransformationConfigurationProvider transformations) : base(logger)
    {
        _configurationGateways = configurationGateways;
        _transformations = transformations;
    }

    /// <inheritdoc/>
    protected override string ResourceName => "field-mapping-transformations";

    /// <inheritdoc/>
    protected override string ReadPolicy => "datasets:read";

    /// <inheritdoc/>
    protected override string Route => "/field-mappings/{FieldMappingId}/transformations";

    /// <inheritdoc/>
    protected override string EndpointSummary => "List transformations attached to a field mapping";

    /// <inheritdoc/>
    protected override string EndpointDescription =>
        "Returns the transformations applied to a field mapping, in the order they run.";

    /// <inheritdoc/>
    protected override Task<Result<List<FieldMappingTransformationPayload>>> LoadItems(CancellationToken ct)
    {
        var routeValue = HttpContext.Request.RouteValues["FieldMappingId"]?.ToString();
        if (!Guid.TryParse(routeValue, out var fieldMappingId))
        {
            // Why fail: an empty list here is indistinguishable from a field mapping that genuinely
            // has no transformations, so a mistyped id reads to the caller as a chain that was lost.
            return Task.FromResult<Result<List<FieldMappingTransformationPayload>>>(Failure.From(FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.FieldMappingIdInvalid(Logger, routeValue ?? string.Empty)));
        }

        return LoadTransforms(fieldMappingId, ct);
    }

    /// <summary>Loads a field mapping's attachments and describes each attached transformation.</summary>
    protected virtual async Task<Result<List<FieldMappingTransformationPayload>>> LoadTransforms(
        Guid fieldMappingId, CancellationToken ct)
    {
        FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.ListingTransforms(Logger);

        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<List<FieldMappingTransformationPayload>>();

        var attached = await FieldMappingTransformations
            .ForFieldMapping(gatewayValue!, _transformations.DataStoreName, fieldMappingId, ct)
            .ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue))
        {
            FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.ListTransformsFailed(Logger, fieldMappingId);
            return attached.PassUp<List<FieldMappingTransformationPayload>>();
        }

        // Only the attached transformations are read, each whole for its parameters -- not every
        // transformation there is, to name the few this mapping uses (FDW-951).
        var payloads = new List<FieldMappingTransformationPayload>(attachedValue!.Count);
        foreach (var attachment in attachedValue)
        {
            var read = await _transformations.Get(attachment.TransformationId, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
                return read.PassUp<List<FieldMappingTransformationPayload>>();
            if (readValue is not { } found)
                return Failure.From(FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.TransformationNotFound(Logger, attachment.TransformationId.ToString()));
            if (found is not IFieldTransformationConfiguration transformation)
                return Failure.From(FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.TransformationNotFieldLevel(Logger, found.Name, found.Implementation));

            payloads.Add(new FieldMappingTransformationPayload
            {
                FieldMappingId = fieldMappingId,
                TransformationName = transformation.Name,
                TransformationType = transformation.TransformationType,
                Ordinal = attachment.Ordinal,
                IsSystemProvided = transformation.IsSystemProvided,
                Parameters = TransformationEndpointSupport.ToParameterPayloads(transformation.Parameters)
            });
        }

        FieldMappingTransformationEndpointLog<CrudListEndpointBase<FieldMappingTransformationPayload>>.ListedTransforms(Logger, payloads.Count);
        return Result<List<FieldMappingTransformationPayload>>.Succeeded(payloads);
    }
}
