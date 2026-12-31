using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// Makes the claim of a run in the operational database from what the scheduler works out for it (FDW-6939): the cap of its
/// pipeline and the key its pipeline states; what the run writes is no part of it (FDW-9066). The same claim for a run carried out at once and for a queued run, so the two see each other.
/// </summary>
public static class PipelineRunClaimRequests
{
    private static readonly IReadOnlyDictionary<string, object?> NoParameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes the claim of one run.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="request">The run.</param>
    /// <param name="claim">What the scheduler works out for the run (<see cref="PipelineRunClaims.For"/>).</param>
    /// <param name="claimKeyTemplate">The pipeline's key template; null or empty when the pipeline states none.</param>
    /// <param name="executingHost">The host's application name, as the run's record states it.</param>
    /// <param name="executingSlot">The slot of the host's copy; null for a host that is not on slots.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The claim to make, or the coded failure.</returns>
    [ReturnsResultCodes(60864, 91010)]
    [ReturnsResultCodeRange(60861, 60862)]
    [ReturnsResultCodeRange(60871, 60873)]
    public static Result<PipelineRunClaimRequest> Of<TOwner>(
        PipelineExecutionRequest request, PipelineRunClaim claim, string? claimKeyTemplate, string executingHost, string? executingSlot, ILogger<TOwner> logger)
    {
        if (request.TenantId is not { } tenant)
            return Failure.From(PipelineRunClaimLog<TOwner>.RunHasNoTenant(logger, request.ExecutionId));

        var keys = new List<PipelineRunClaimKey>();
        if (claim.Cap is { } cap)
        {
            var capKey = PipelineRunClaimKeys.PipelineCap(request.PipelineId, cap.Limit, logger);
            if (!capKey.HasSucceeded(out var capKeyValue) || capKeyValue is null)
                return capKey.PassUp<PipelineRunClaimRequest>();

            keys.Add(capKeyValue);
        }

        if (!string.IsNullOrEmpty(claimKeyTemplate))
        {
            var expanded = PipelineRunClaimKeyTemplate.Expand(claimKeyTemplate, request.Parameters is { } supplied ? supplied : NoParameters, logger);
            if (!expanded.HasSucceeded(out var expandedValue) || expandedValue is null)
                return expanded.PassUp<PipelineRunClaimRequest>();

            var stated = PipelineRunClaimKeys.Stated(tenant, expandedValue, logger);
            if (!stated.HasSucceeded(out var statedValue) || statedValue is null)
                return stated.PassUp<PipelineRunClaimRequest>();

            keys.Add(statedValue);
        }

        return Result<PipelineRunClaimRequest>.Succeeded(new PipelineRunClaimRequest(tenant, request.ExecutionId, request.PipelineId, keys, executingHost, executingSlot));
    }
}
