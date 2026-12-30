using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using Fdw.Orchestration.Abstractions;
using Fdw.Orchestration.Abstractions.Logging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Orchestration.Caching;

/// <summary>
/// Builds the key a cacheable step's result is stored and read under (FDW-9359).
/// </summary>
/// <remarks>
/// <para>
/// The key states the tenant the execution runs in, then a SHA-256 of the orchestration id, the step id and the CONTENT of the step's input. The cache is one per process (or one
/// distributed store), so a key with no tenant would give a second tenant's step of the same id the first tenant's result; and the old key's input part was the dictionary object's
/// reference hash, which neither told two inputs apart reliably nor matched two equal inputs held in two objects, and differed on each host.
/// </para>
/// <para>
/// The lookup and the store both build the key here; nothing else states one. When the key cannot be stated (the execution has no active tenant, or an input value has no JSON form)
/// the result is a failure that says which, and the executor neither reads nor writes the cache for that step. No tenant is assumed and no placeholder stands in for one.
/// </para>
/// <para>
/// The input's top-level keys are written in ordinal order, so two dictionaries of equal content share a key whatever order they were filled in; a nested dictionary is written in
/// its own order, so equal content in a different nested order misses the cache and runs the step, which is the safe direction.
/// </para>
/// </remarks>
public static class OrchestrationStepCacheKey
{
    /// <summary>
    /// Builds the key for a step of the execution a context stands for.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="context">The execution; its services state the active tenant and its orchestration states the orchestration id.</param>
    /// <param name="stepId">The step's id.</param>
    /// <param name="inputData">The input the step runs on.</param>
    /// <param name="logger">The logger the failure messages are written to.</param>
    /// <returns>The key; or a failure when no tenant is active or the input has no JSON form.</returns>
    [ReturnsResultCodeRange(21001, 21002)]
    public static Result<string> Build<TOwner>(
        IOrchestrationContext context,
        string stepId,
        IReadOnlyDictionary<string, object?> inputData,
        ILogger<TOwner> logger)
    {
        var tenantId = ActiveTenant(context);
        if (tenantId is null)
            return Failure.From(OrchestrationLogger<TOwner>.StepCacheKeyTenantNotStated(logger, context.ExecutionId.ToString(), stepId));

        try
        {
            var content = JsonSerializer.SerializeToUtf8Bytes(
                new object?[] { context.Orchestration.OrchestrationId, stepId, new SortedDictionary<string, object?>(CopyOf(inputData), StringComparer.Ordinal) });
            return Result<string>.Succeeded($"orchestration:step:{tenantId.Value:N}:{Convert.ToHexString(SHA256.HashData(content))}");
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException or InvalidOperationException)
        {
            return Failure.From(OrchestrationLogger<TOwner>.StepCacheKeyInputNotKeyable(logger, ex, context.ExecutionId.ToString(), stepId, ex.Message));
        }
    }

    private static Guid? ActiveTenant(IOrchestrationContext context)
    {
        return (context.Services.GetService(typeof(IAuthenticationContextAccessor)) as IAuthenticationContextAccessor)?.Current?.ActiveTenantId;
    }

    private static Dictionary<string, object?> CopyOf(IReadOnlyDictionary<string, object?> inputData)
    {
        return new Dictionary<string, object?>(inputData, StringComparer.Ordinal);
    }
}
