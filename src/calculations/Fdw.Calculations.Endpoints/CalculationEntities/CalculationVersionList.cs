using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// Lists the versions of a calculation at the places the caller may read, nearest the caller first (FDW-2560). The calculation itself is the tenant's
/// version, and the nearest version to the caller is the one that applies. A place the caller may not read is absent from the answer, not blanked.
/// </summary>
internal static class CalculationVersionList
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<CalculationVersionsResponse>> Run<TOwner>(
        CalculationVersionServices services, IPlaceNames names, Guid calculationId, CallerPlace origin, string readRight, int maxVersions, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var calculation = await services.Calculations.Get(calculationId, cancellationToken).ConfigureAwait(false);
        if (!calculation.HasSucceeded(out var calculationValue))
        {
            return calculation.PassUp<CalculationVersionsResponse>();
        }

        if (calculationValue is not { } baseCalculation)
        {
            return Failure.From(CalculationVersionLog<TOwner>.CalculationNotFound(logger, calculationId.ToString("D")));
        }

        var versions = await PlaceVersions.Entries(
            CalculationVersionSource.Of(services.Versions),
            services.Ancestry,
            services.Authority,
            names,
            baseCalculation.Id,
            baseCalculation.Name,
            baseCalculation.Description,
            row => row.Description,
            origin,
            readRight,
            maxVersions,
            logger,
            cancellationToken).ConfigureAwait(false);
        if (!versions.HasSucceeded(out var versionsValue) || versionsValue is not { } found)
        {
            return versions.PassUp<CalculationVersionsResponse>();
        }

        var entries = found
            .Select(version => new CalculationVersionResponse(version.PlaceKind, version.PlaceId, version.Depth, version.Payload, version.Label, version.IsBase, version.Applies))
            .ToList();
        CalculationVersionLog<TOwner>.Listed(logger, baseCalculation.Name, entries.Count, $"{origin.Kind} '{origin.Id:D}'");
        return Result<CalculationVersionsResponse>.Succeeded(new CalculationVersionsResponse(baseCalculation.Id, baseCalculation.Name, origin.Kind, origin.Id, entries));
    }
}
