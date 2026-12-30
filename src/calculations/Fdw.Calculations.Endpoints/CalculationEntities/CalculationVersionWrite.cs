using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// Saves and deletes the version of a calculation held at a place (FDW-2560). The place must be an organization or a workspace of the caller's tenant,
/// and the caller must hold the write right there; the tenant's version is the calculation itself, written by the calculation's own routes.
/// </summary>
internal static class CalculationVersionWrite
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<SavedCalculationVersionResponse>> Save<TOwner>(
        CalculationVersionServices services, SaveCalculationVersionRequest request, Guid callerTenantId, string writeRight, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var calculation = await services.Calculations.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (!calculation.HasSucceeded(out var calculationValue))
        {
            return calculation.PassUp<SavedCalculationVersionResponse>();
        }

        if (calculationValue is not { } baseCalculation)
        {
            return Failure.From(CalculationVersionLog<TOwner>.CalculationNotFound(logger, request.Id.ToString("D")));
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            return Failure.From(CalculationVersionLog<TOwner>.DescriptionEmpty(logger, baseCalculation.Name));
        }

        var allowed = await CallerPlaces.CanWrite(
            services.Ancestry, services.Authority, request.PlaceKind, request.PlaceId, callerTenantId, writeRight, logger, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<SavedCalculationVersionResponse>();
        }

        var name = NameOf(baseCalculation.Name, request);
        var existing = await services.Versions.Get(name, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp<SavedCalculationVersionResponse>();
        }

        ICalculationVersionImplementationConfiguration version;
        if (existingValue is { } held)
        {
            version = held;
        }
        else
        {
            version = new CalculationVersionImplementationConfiguration
            {
                Name = name,
                BaseCalculationId = baseCalculation.Id,
                CalculationName = baseCalculation.Name,
                ScopeKind = request.PlaceKind,
                ScopeId = request.PlaceId,
            };
        }

        version.Description = request.Description;

        var saved = await services.Versions.Save(version, "CalculationVersion", "CalculationVersion", name, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<SavedCalculationVersionResponse>();
        }

        CalculationVersionLog<TOwner>.Saved(logger, baseCalculation.Name, PlaceText(request));
        return Result<SavedCalculationVersionResponse>.Succeeded(new SavedCalculationVersionResponse(request.PlaceKind, request.PlaceId, request.Description));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Delete<TOwner>(
        CalculationVersionServices services, CalculationVersionPlaceRequest request, Guid callerTenantId, string writeRight, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var calculation = await services.Calculations.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (!calculation.HasSucceeded(out var calculationValue))
        {
            return calculation.PassUp();
        }

        if (calculationValue is not { } baseCalculation)
        {
            return Failure.From(CalculationVersionLog<TOwner>.CalculationNotFound(logger, request.Id.ToString("D")));
        }

        var allowed = await CallerPlaces.CanWrite(
            services.Ancestry, services.Authority, request.PlaceKind, request.PlaceId, callerTenantId, writeRight, logger, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        var name = NameOf(baseCalculation.Name, request);
        var existing = await services.Versions.Get(name, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp();
        }

        if (existingValue is null)
        {
            return Failure.From(CalculationVersionLog<TOwner>.VersionNotFound(logger, baseCalculation.Name, PlaceText(request)));
        }

        var deleted = await services.Versions.Delete(name, cancellationToken).ConfigureAwait(false);
        if (deleted.IsSuccess)
        {
            CalculationVersionLog<TOwner>.Deleted(logger, baseCalculation.Name, PlaceText(request));
        }

        return deleted;
    }

    // The stored name: the calculation's name joined to the place, so it is unique per place and a name still finds exactly one row.
    private static string NameOf(string calculationName, CalculationVersionPlaceRequest place)
        => string.Create(CultureInfo.InvariantCulture, $"{calculationName}@{place.PlaceKind}:{place.PlaceId:D}");

    private static string PlaceText(CalculationVersionPlaceRequest place)
        => string.Create(CultureInfo.InvariantCulture, $"{place.PlaceKind} '{place.PlaceId:D}'");
}
