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
/// Attaches an existing transformation to a field mapping at a position in its chain (FDW-846):
/// <c>POST /field-mappings/{FieldMappingId}/transformations</c>. Define transformations at <c>/transformations</c>.
/// </summary>
public abstract class SaveFieldMappingTransformationEndpointBase : CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>
{
    private readonly TransformationConfigurationProvider _transformations;
    private readonly IConfigurationGatewayProvider _configurationGateways;

    /// <summary>Initializes a new instance of the <see cref="SaveFieldMappingTransformationEndpointBase"/> class.</summary>
    /// <remarks>
    /// The attachments are configuration rows in the transformation store the host declared, so they are written
    /// through that store's configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected SaveFieldMappingTransformationEndpointBase(ILogger<SaveFieldMappingTransformationEndpointBase> logger,
        IConfigurationGatewayProvider configurationGateways, TransformationConfigurationProvider transformations) : base(logger)
    {
        _configurationGateways = configurationGateways;
        _transformations = transformations;
    }

    /// <inheritdoc/>
    protected override string ResourceName => "field-mapping-transformations";

    /// <inheritdoc/>
    protected override string WritePolicy => "datasets:write";

    /// <inheritdoc/>
    protected override string Route => "/field-mappings/{FieldMappingId}/transformations";

    /// <inheritdoc/>
    protected override string EndpointSummary => "Attach a transformation to a field mapping";

    /// <inheritdoc/>
    protected override string EndpointDescription =>
        "Applies an existing transformation (see /transformations) to a field mapping at the given position in its chain.";

    /// <inheritdoc/>
    protected override string GetResourceName(SaveFieldMappingTransformationRequest request) => request.TransformationName;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(SaveFieldMappingTransformationRequest request, CancellationToken ct)
    {
        var transformation = await _transformations.Get(request.TransformationName, ct).ConfigureAwait(false);
        if (!transformation.HasSucceeded(out var transformationValue))
            return transformation.PassUp<bool>();
        if (transformationValue is null)
            return Result<bool>.Succeeded(false);

        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<bool>();

        var attached = await FieldMappingTransformations
            .ForFieldMapping(gatewayValue!, _transformations.DataStoreName, request.FieldMappingId, ct)
            .ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue))
            return attached.PassUp<bool>();

        return Result<bool>.Succeeded(attachedValue!.Any(a => a.TransformationId == transformationValue.Id));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> ValidateCreate(SaveFieldMappingTransformationRequest request, CancellationToken ct)
    {
        var transformation = await _transformations.Get(request.TransformationName, ct).ConfigureAwait(false);
        if (!transformation.HasSucceeded(out var transformationValue))
            return transformation.PassUp();

        if (transformationValue is null)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.TransformationNotFound(Logger, request.TransformationName));

        // Only a transformation of one column attaches to a field mapping; the set kinds run in pipeline stages.
        return transformationValue is IFieldTransformationConfiguration
            ? Result.Succeeded()
            : Failure.From(FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.TransformationNotFieldLevel(
                Logger, request.TransformationName, transformationValue.Implementation));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<FieldMappingTransformationPayload>> Create(
        SaveFieldMappingTransformationRequest request, CancellationToken ct)
    {
        FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.SavingTransform(Logger, request.TransformationName);

        var transformation = await _transformations.Get(request.TransformationName, ct).ConfigureAwait(false);
        if (!transformation.HasSucceeded(out var transformationValue))
            return transformation.PassUp<FieldMappingTransformationPayload>();
        if (transformationValue is null)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.TransformationNotFound(Logger, request.TransformationName));
        if (transformationValue is not IFieldTransformationConfiguration field)
            return Failure.From(FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.TransformationNotFieldLevel(
                    Logger, request.TransformationName, transformationValue.Implementation));

        var gateway = _configurationGateways.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<FieldMappingTransformationPayload>();

        var saved = await FieldMappingTransformations
            .Save(gatewayValue!, _transformations.DataStoreName, new FieldMappingTransformationConfiguration
            {
                Id = Guid.CreateVersion7(),
                DataSetFieldMappingId = request.FieldMappingId,
                TransformationId = field.Id,
                Ordinal = request.Ordinal
            }, ct)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.SaveTransformFailed(Logger, request.TransformationName);
            return saved.PassUp<FieldMappingTransformationPayload>();
        }

        FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<SaveFieldMappingTransformationRequest, FieldMappingTransformationPayload>>.SavedTransform(Logger, request.TransformationName);
        return Result<FieldMappingTransformationPayload>.Succeeded(new FieldMappingTransformationPayload
        {
            FieldMappingId = request.FieldMappingId,
            TransformationName = field.Name,
            TransformationType = field.TransformationType,
            Ordinal = request.Ordinal,
            IsSystemProvided = field.IsSystemProvided,
            Parameters = TransformationEndpointSupport.ToParameterPayloads(field.Parameters)
        });
    }
}
