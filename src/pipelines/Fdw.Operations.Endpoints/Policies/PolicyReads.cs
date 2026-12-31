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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PolicyPayload?>> Find(IPolicyConfigurationProvider policies, Guid id, ILogger logger, CancellationToken ct)
    {
        var stored = await policies.Get(id, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<PolicyPayload?>();
        }

        return storedValue is { } policy
            ? Result<PolicyPayload?>.Succeeded(PolicyMapper.ToPayload(policy))
            : NotFound(id, logger).PassUp<PolicyPayload?>();
    }

    /// <summary>The refusal of a policy Id no policy has: <c>PolicyNotFound</c> (OPS-31010).</summary>
    /// <param name="id">The policy's Id.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(31010)]
    public static Result NotFound(Guid id, ILogger logger) =>
        Failure.From(OperationsResultCodes.ByName("PolicyNotFound"), logger, ResultDetails.Create().With("PolicyId", id));

    /// <summary>The policy just saved under the name, whole; a failure when it cannot be read back.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="policies">The policy configuration provider.</param>
    /// <param name="name">The policy's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The payload, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PolicyPayload>> Read<TOwner>(IPolicyConfigurationProvider policies, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var stored = await policies.Get(name, ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<PolicyPayload>();
        }

        return storedValue is { } policy
            ? Result<PolicyPayload>.Succeeded(PolicyMapper.ToPayload(policy))
            : Failure.From(PolicyEndpointLog<TOwner>.SavedButUnreadable(logger, name));
    }

    /// <summary>The rules of the evaluations that fire the policy, in evaluation name and rule order.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="evaluations">The evaluation configuration provider.</param>
    /// <param name="id">The policy's Id.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The usages, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<PolicyUsageResponse>>> Usages<TOwner>(IEvaluationConfigurationProvider evaluations, Guid id, ILogger<TOwner> logger, CancellationToken ct)
    {
        var all = await evaluations.Get(ConfigurationLevels.WholeAggregate, ct).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is not { } stored)
        {
            return all.PassUp<IReadOnlyList<PolicyUsageResponse>>();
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
        PolicyEndpointLog<TOwner>.UsagesRead(logger, id, usages.Count);
        return Result<IReadOnlyList<PolicyUsageResponse>>.Succeeded(usages);
    }
}
