using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>The reads the policy routes share (FDW-9493): a policy by its Id or its name, whole, and the rules that fire a policy.</summary>
public static class PolicyReads
{
    /// <summary>The policy with the Id, whole; <c>PolicyNotFound</c> (OPS-31010) when there is no such policy, which the result mapper answers 404.</summary>
    /// <param name="policies">The policy configuration provider.</param>
    /// <param name="id">The policy's Id.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The payload, or the failure of the read.</returns>
    public static async Task<IGenericResult<PolicyPayload?>> Find(IPolicyConfigurationProvider policies, Guid id, ILogger logger, CancellationToken ct)
    {
        var stored = await policies.Get(id, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.ToNewResult<PolicyPayload?>();
        }

        return stored.Value is { } policy
            ? GenericResult<PolicyPayload?>.Success(PolicyMapper.ToPayload(policy))
            : NotFound(id, logger).ToNewResult<PolicyPayload?>();
    }

    /// <summary>The refusal of a policy Id no policy has: <c>PolicyNotFound</c> (OPS-31010).</summary>
    /// <param name="id">The policy's Id.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult NotFound(Guid id, ILogger logger) =>
        GenericResult.Failure(OperationsResultCodes.ByName("PolicyNotFound"), logger, ResultDetails.Create().With("PolicyId", id));

    /// <summary>The policy just saved under the name, whole; a failure when it cannot be read back.</summary>
    /// <param name="policies">The policy configuration provider.</param>
    /// <param name="name">The policy's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The payload, or the failure.</returns>
    public static async Task<IGenericResult<PolicyPayload>> Read(IPolicyConfigurationProvider policies, string name, ILogger logger, CancellationToken ct)
    {
        var stored = await policies.Get(name, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.ToNewResult<PolicyPayload>();
        }

        return stored.Value is { } policy
            ? GenericResult<PolicyPayload>.Success(PolicyMapper.ToPayload(policy))
            : GenericResult<PolicyPayload>.Failure(PolicyEndpointLog.SavedButUnreadable(logger, name));
    }

    /// <summary>The rules of the evaluations that fire the policy, in evaluation name and rule order.</summary>
    /// <param name="evaluations">The evaluation configuration provider.</param>
    /// <param name="id">The policy's Id.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The usages, or the failure of the read.</returns>
    public static async Task<IGenericResult<IReadOnlyList<PolicyUsageResponse>>> Usages(IEvaluationConfigurationProvider evaluations, Guid id, ILogger logger, CancellationToken ct)
    {
        var all = await evaluations.Get(ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (all.IsFailure || all.Value is not { } stored)
        {
            return all.ToNewResult<IReadOnlyList<PolicyUsageResponse>>();
        }

        List<PolicyUsageResponse> usages =
        [
            .. stored
                .SelectMany(evaluation => evaluation.Rules
                    .Where(rule => rule.PolicyId == id)
                    .Select(rule => new PolicyUsageResponse { EvaluationId = evaluation.Id, EvaluationName = evaluation.Name, RuleNumber = rule.Ordinal }))
                .OrderBy(usage => usage.EvaluationName, StringComparer.Ordinal)
                .ThenBy(usage => usage.RuleNumber),
        ];
        PolicyEndpointLog.UsagesRead(logger, id, usages.Count);
        return GenericResult<IReadOnlyList<PolicyUsageResponse>>.Success(usages);
    }
}
