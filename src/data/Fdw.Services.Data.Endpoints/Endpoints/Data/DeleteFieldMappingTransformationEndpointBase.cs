using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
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
/// Detaches a transformation from a field mapping (FDW-846):
/// <c>DELETE /field-mappings/{FieldMappingId}/transformations/{TransformationName}</c>. The transformation
/// itself, and every other field mapping it is attached to, is untouched.
/// </summary>
public abstract class DeleteFieldMappingTransformationEndpointBase : CrudDeleteEndpointBase<DeleteFieldMappingTransformationRequest>
{
    private readonly TransformationConfigurationProvider _transformations;
    private readonly IConfigurationGatewayProvider _configurationGateways;

    /// <summary>Initializes a new instance of the <see cref="DeleteFieldMappingTransformationEndpointBase"/> class.</summary>
    /// <remarks>
    /// The attachments are configuration rows in the transformation store the host declared, so they are read and
    /// retired through that store's configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected DeleteFieldMappingTransformationEndpointBase(ILogger<DeleteFieldMappingTransformationEndpointBase> logger,
        IConfigurationGatewayProvider configurationGateways, TransformationConfigurationProvider transformations) : base(logger)
    {
        _configurationGateways = configurationGateways;
        _transformations = transformations;
    }

    /// <inheritdoc/>
    protected override string ResourceName => "field-mapping-transformations";

    /// <inheritdoc/>
    protected override string DeletePolicy => "datasets:delete";

    /// <inheritdoc/>
    protected override string Route => "/field-mappings/{FieldMappingId}/transformations/{TransformationName}";

    /// <inheritdoc/>
    protected override string EndpointSummary => "Detach a transformation from a field mapping";

    /// <inheritdoc/>
    protected override string EndpointDescription =>
        "Stops applying a transformation to a field mapping. The transformation itself is not deleted.";

    /// <inheritdoc/>
    protected override string GetResourceIdentifier(DeleteFieldMappingTransformationRequest request) => request.TransformationName;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(DeleteFieldMappingTransformationRequest request, CancellationToken ct)
    {
        var attachment = await FindAttachment(request, ct).ConfigureAwait(false);
        if (!attachment.HasSucceeded(out var attachmentValue))
            return attachment.PassUp<bool>();

        return Result<bool>.Succeeded(attachmentValue is not null);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(DeleteFieldMappingTransformationRequest request, CancellationToken ct)
    {
        FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<DeleteFieldMappingTransformationRequest>>.DeletingTransform(Logger, request.TransformationName);

        var attachment = await FindAttachment(request, ct).ConfigureAwait(false);
        if (!attachment.HasSucceeded(out var attachmentValue))
            return attachment.PassUp();
        if (attachmentValue is null)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<DeleteFieldMappingTransformationRequest>>.TransformationNotAttached(
                Logger, request.FieldMappingId, request.TransformationName));

        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        var retired = await FieldMappingTransformations
            .Retire(gatewayValue!, _transformations.DataStoreName, attachmentValue.Id, ct)
            .ConfigureAwait(false);
        if (!retired.IsSuccess)
        {
            FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<DeleteFieldMappingTransformationRequest>>.DeleteTransformFailed(Logger, request.TransformationName);
            return retired;
        }

        FieldMappingTransformationEndpointLog<CrudDeleteEndpointBase<DeleteFieldMappingTransformationRequest>>.DeletedTransform(Logger, request.TransformationName);
        return Result.Succeeded();
    }

    // The attachment is addressed by the pair (field mapping, transformation name); its own Id is
    // only what the retire command needs.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<FieldMappingTransformationConfiguration?>> FindAttachment(
        DeleteFieldMappingTransformationRequest request, CancellationToken ct)
    {
        var transformation = await _transformations.Get(request.TransformationName, ct).ConfigureAwait(false);
        if (!transformation.HasSucceeded(out var transformationValue))
            return transformation.PassUp<FieldMappingTransformationConfiguration?>();
        if (transformationValue is null)
            return Result<FieldMappingTransformationConfiguration?>.NoValue();

        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<FieldMappingTransformationConfiguration?>();

        var attached = await FieldMappingTransformations
            .ForFieldMapping(gatewayValue!, _transformations.DataStoreName, request.FieldMappingId, ct)
            .ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue))
            return attached.PassUp<FieldMappingTransformationConfiguration?>();

        return (attachedValue!.FirstOrDefault(a => a.TransformationId == transformationValue.Id)) is { } found ? Result<FieldMappingTransformationConfiguration?>.Succeeded(found) : Result<FieldMappingTransformationConfiguration?>.NoValue();
    }
}
