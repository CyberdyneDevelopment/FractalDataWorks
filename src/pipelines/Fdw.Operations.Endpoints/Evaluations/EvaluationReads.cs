using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Reads an evaluation as a payload (FDW-3948).</summary>
public static class EvaluationReads
{
    /// <summary>Reads an evaluation by name.</summary>
    /// <param name="evaluations">The evaluation provider.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The payload; a null value when no evaluation has that name; a failure when it cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<EvaluationPayload?>> Find(IEvaluationConfigurationProvider evaluations, string name, ILogger logger, CancellationToken ct)
    {
        var stored = await evaluations.Get(name, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<EvaluationPayload?>();
        }

        if (storedValue is null)
        {
            return Result<EvaluationPayload?>.NoValue();
        }

        var payload = EvaluationMapper.ToPayload(storedValue, logger);
        return !payload.HasSucceeded(out var payloadValue) ? payload.PassUp<EvaluationPayload?>() : payloadValue is null ? Result<EvaluationPayload?>.NoValue() : Result<EvaluationPayload?>.Succeeded(payloadValue);
    }

    /// <summary>Reads an evaluation that has just been written; one that is not there is an error, not a null.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="evaluations">The evaluation provider.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The payload; a failure when it cannot be read back.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<EvaluationPayload>> Read<TOwner>(IEvaluationConfigurationProvider evaluations, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var found = await Find(evaluations, name, logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<EvaluationPayload>();
        }

        if (foundValue is null)
        {
            EvaluationEndpointLog<TOwner>.SavedButUnreadable(logger, name);
            return EvaluationRefusal.Of<EvaluationPayload>(name, "it was saved and cannot be read back", logger);
        }

        return Result<EvaluationPayload>.Succeeded(foundValue);
    }
}
