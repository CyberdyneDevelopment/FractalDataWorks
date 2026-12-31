using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Deletes a transformation (FDW-846): <c>DELETE /transformations/{Name}</c>. Refused while it is attached
/// to a field mapping, and for system-provided ones.
/// </summary>
public abstract class DeleteTransformationEndpointBase : CrudDeleteEndpointBase<TransformationNameRequest>
{
    private readonly TransformationConfigurationProvider _transformations;
    private readonly IConfigurationGatewayProvider _configurationGateways;

    /// <summary>Initializes a new instance of the <see cref="DeleteTransformationEndpointBase"/> class.</summary>
    /// <remarks>
    /// The attachments are configuration rows in the transformation store the host declared, so they are read through
    /// that store's configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected DeleteTransformationEndpointBase(ILogger<DeleteTransformationEndpointBase> logger,
        IConfigurationGatewayProvider configurationGateways, TransformationConfigurationProvider transformations) : base(logger)
    {
        _configurationGateways = configurationGateways;
        _transformations = transformations;
    }

    /// <inheritdoc/>
    protected override string ResourceName => "transformations";

    /// <inheritdoc/>
    protected override string DeletePolicy => "datasets:delete";

    /// <inheritdoc/>
    protected override string GetResourceIdentifier(TransformationNameRequest request) => request.Name;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(TransformationNameRequest request, CancellationToken ct)
    {
        var found = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<bool>();

        return Result<bool>.Succeeded(foundValue is not null);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> ValidateDelete(TransformationNameRequest request, CancellationToken ct)
    {
        var found = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();
        if (foundValue is null)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<TransformationNameRequest>>.TransformationNotFound(Logger, request.Name));

        if (foundValue.IsSystemProvided)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<TransformationNameRequest>>.SystemProvidedTransformationImmutable(Logger, request.Name));

        // Why refuse rather than cascade: detaching it silently would change what every one of those
        // field mappings produces. The caller detaches deliberately first.
        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        var attached = await FieldMappingTransformations
            .ForTransformation(gatewayValue!, _transformations.DataStoreName, foundValue.Id, ct)
            .ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue))
            return attached.PassUp();
        if (attachedValue!.Count > 0)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<TransformationNameRequest>>.TransformationStillAttached(Logger, request.Name, attachedValue.Count));

        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(TransformationNameRequest request, CancellationToken ct)
    {
        var deleted = await _transformations.Delete(request.Name, ct).ConfigureAwait(false);
        if (!deleted.IsSuccess)
            return deleted;

        FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<TransformationNameRequest>>.TransformationDeleted(Logger, request.Name);
        return Result.Succeeded();
    }
}
