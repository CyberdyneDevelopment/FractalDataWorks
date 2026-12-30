using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Base for the endpoint that defines a transformation of any kind: the request's <c>implementation</c> (Field or Built) says
/// which, and that kind checks the request and builds what is stored.
/// </summary>
public abstract class CreateTransformationEndpointBase : CrudCreateEndpointBase<CreateTransformationRequest, TransformationPayload>
{
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly TransformationKindContext _context;

    /// <summary>Initializes a new instance of the <see cref="CreateTransformationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformations">Reads and writes the Transformation domain.</param>
    /// <param name="settings">Supplies the limits on a calculation.</param>
    protected CreateTransformationEndpointBase(ILogger<CreateTransformationEndpointBase> logger,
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
    protected override string GetResourceName(CreateTransformationRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateTransformationRequest request, CancellationToken ct)
    {
        var found = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (found.IsNone)
            return Result<bool>.Succeeded(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<bool>();

        return Result<bool>.Succeeded(foundValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> ValidateCreate(CreateTransformationRequest request, CancellationToken ct)
        => (await Prepare(request, ct).ConfigureAwait(false)).WithoutValue();

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TransformationPayload>> Create(CreateTransformationRequest request, CancellationToken ct)
    {
        var prepared = await Prepare(request, ct).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue))
            return prepared.PassUp<TransformationPayload>();

        var saved = await _transformations
            .Save(preparedValue!, TransformationDomain.Name, request.Implementation, request.Name, ct)
            .ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved.PassUp<TransformationPayload>();

        var reread = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (reread.IsCancelled)
            return reread.PassUp<TransformationPayload>();
        if (reread.IsFailure)
            return reread.PassUp<TransformationPayload>();
        if (!reread.HasSucceeded(out var rereadValue) || rereadValue is null)
            return Failure.From(
                FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<CreateTransformationRequest, TransformationPayload>>.TransformationNotFound(Logger, request.Name));

        FieldMappingTransformationEndpointLog<CrudCreateEndpointBase<CreateTransformationRequest, TransformationPayload>>.TransformationSaved(Logger, request.Name, request.Implementation);
        return await TransformationEndpointSupport.ToDetail(rereadValue, _context, ct).ConfigureAwait(false);
    }

    // The kind the request names checks it and builds what is stored.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITransformationImplementationConfiguration>> Prepare(CreateTransformationRequest request, CancellationToken ct)
    {
        var kind = TransformationEndpointSupport.FindKind(request.Implementation, Logger);
        return kind.HasSucceeded(out var kindValue)
            ? await kindValue!.Prepare(request, _context, ct).ConfigureAwait(false)
            : kind.PassUp<ITransformationImplementationConfiguration>();
    }
}
