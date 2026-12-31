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
/// Base for the endpoint that reads one transformation of any kind: what every kind has, then what its own kind adds, a
/// Built transformation's formulas among it.
/// </summary>
public abstract class GetTransformationEndpointBase : CrudGetEndpointBase<TransformationNameRequest, TransformationPayload>
{
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly TransformationKindContext _context;

    /// <summary>Initializes a new instance of the <see cref="GetTransformationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformations">Reads the Transformation domain.</param>
    /// <param name="settings">Supplies the limits on a calculation.</param>
    protected GetTransformationEndpointBase(ILogger<GetTransformationEndpointBase> logger,
        ITransformationConfigurationProvider transformations, IEffectiveSettingsProvider settings) : base(logger)
    {
        _transformations = transformations;
        _context = new TransformationKindContext(settings, logger.ForOwner<TransformationKindContext>());
    }

    /// <inheritdoc />
    protected override string ResourceName => "transformations";

    /// <inheritdoc />
    protected override string ReadPolicy => "datasets:read";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(TransformationNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TransformationPayload?>> FindByIdentifier(
        TransformationNameRequest request, CancellationToken ct)
    {
        var found = await _transformations.Get(request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<TransformationPayload?>();

        if (foundValue is null)
            return Result<TransformationPayload?>.NoValue();

        var detail = await TransformationEndpointSupport.ToDetail(foundValue, _context, ct).ConfigureAwait(false);
        return !detail.HasSucceeded(out var detailValue)
            ? detail.PassUp<TransformationPayload?>()
            : detailValue is null ? Result<TransformationPayload?>.NoValue() : Result<TransformationPayload?>.Succeeded(detailValue);
    }
}
