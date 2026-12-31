using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base for the endpoint that changes a transformation of any kind. The stored transformation's own kind checks the change
/// and builds what replaces it; a member the request leaves out keeps its stored value.
/// </summary>
public abstract class UpdateTransformationEndpointBase : CrudUpdateEndpointBase<UpdateTransformationRequest, TransformationPayload>
{
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly TransformationKindContext _context;

    /// <summary>Initializes a new instance of the <see cref="UpdateTransformationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformations">Reads and writes the Transformation domain.</param>
    /// <param name="settings">Supplies the limits on a calculation.</param>
    protected UpdateTransformationEndpointBase(ILogger<UpdateTransformationEndpointBase> logger,
        ITransformationConfigurationProvider transformations, IEffectiveSettingsProvider settings) : base(logger)
    {
        _transformations = transformations;
        _context = new TransformationKindContext(settings, logger.ForOwner<TransformationKindContext>());
    }

    /// <inheritdoc />
    protected override string ResourceName => "transformations";

    /// <inheritdoc />
    protected override string WritePolicy => "datasets:write";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateTransformationRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TransformationPayload?>> FindForUpdate(
        UpdateTransformationRequest request, CancellationToken ct)
    {
        var found = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (found.IsNone)
            return Result<TransformationPayload?>.NoValue();

        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<TransformationPayload?>();

        return foundValue is null
            ? Result<TransformationPayload?>.NoValue()
            : Result<TransformationPayload?>.Succeeded(TransformationEndpointSupport.ToPayload(foundValue));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> ValidateUpdate(
        UpdateTransformationRequest request, TransformationPayload existing, CancellationToken ct)
    {
        if (existing.IsSystemProvided)
            return Failure.From(
                FieldMappingTransformationEndpointLog<CrudUpdateEndpointBase<UpdateTransformationRequest, TransformationPayload>>.SystemProvidedTransformationImmutable(Logger, existing.Name));

        var current = await Current(request.Name, ct).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue))
            return current.PassUp();

        return (await Prepare(request, currentValue!, ct).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TransformationPayload>> Update(
        UpdateTransformationRequest request, TransformationPayload existing, CancellationToken ct)
    {
        var current = await Current(request.Name, ct).ConfigureAwait(false);
        if (!current.HasSucceeded(out var storedValue))
            return current.PassUp<TransformationPayload>();

        var stored = storedValue!;
        var prepared = await Prepare(request, stored, ct).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue))
            return prepared.PassUp<TransformationPayload>();

        var saved = await _transformations
            .Update(preparedValue!, TransformationDomain.Name, stored.Implementation, request.Name, ct)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved.PassUp<TransformationPayload>();

        var reread = (await _transformations.Get(request.Name, ct).ConfigureAwait(false)).WhenAbsent(() =>
            Failure.From(FieldMappingTransformationEndpointLog<CrudUpdateEndpointBase<UpdateTransformationRequest, TransformationPayload>>.TransformationNotFound(Logger, request.Name)));
        if (!reread.HasSucceeded(out var rereadValue))
            return reread.PassUp<TransformationPayload>();

        FieldMappingTransformationEndpointLog<CrudUpdateEndpointBase<UpdateTransformationRequest, TransformationPayload>>.TransformationSaved(Logger, request.Name, stored.Implementation);
        return await TransformationEndpointSupport.ToDetail(rereadValue!, _context, ct).ConfigureAwait(false);
    }

    // A failed read is passed up with its own code; only a transformation that is not there answers TransformationNotFound (FDW-8952).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITransformationImplementationConfiguration>> Current(string name, CancellationToken ct) =>
        (await _transformations.Get(name, ct).ConfigureAwait(false)).WhenAbsent(() =>
            Failure.From(FieldMappingTransformationEndpointLog<CrudUpdateEndpointBase<UpdateTransformationRequest, TransformationPayload>>.TransformationNotFound(Logger, name)));

    // The stored transformation's own kind checks the change and builds what replaces it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITransformationImplementationConfiguration>> Prepare(
        UpdateTransformationRequest request, ITransformationImplementationConfiguration current, CancellationToken ct)
    {
        var kind = TransformationEndpointSupport.FindKind(current.Implementation, Logger);
        if (!kind.HasSucceeded(out var kindValue))
            return kind.PassUp<ITransformationImplementationConfiguration>();

        return await kindValue!.PrepareUpdate(request, current, _context, ct).ConfigureAwait(false);
    }
}
