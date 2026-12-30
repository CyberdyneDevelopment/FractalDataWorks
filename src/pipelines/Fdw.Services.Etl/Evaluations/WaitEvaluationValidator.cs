using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Checks the level of evaluations on waiting runs an owner states before it is written (FDW-3161, FDW-3975): its mode is stated, is an option, and is one the owner can
/// state. The evaluations are attached to the owner as evaluation types and are checked by their own validators.
/// </summary>
public static class WaitEvaluationValidator
{
    /// <summary>Checks a level.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="ownerKind">Whether the owner is the server, a pipeline or a schedule.</param>
    /// <param name="level">The level as the API states it.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a refusal naming the member and what is wrong with it.</returns>
    [ReturnsResultCodes(21800, 22157, 90002, 91010)]
    public static Result Check<TOwner>(string ownerKind, WaitEvaluationLevelPayload level, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return Failure.From(WaitEvaluationLog<TOwner>.OwnerKindRequired(logger));

        var mode = ModeOf(ownerKind, level, logger);
        return !mode.HasSucceeded(out _) ? mode.PassUp() : Result.Succeeded();
    }

    [ReturnsResultCodes(22157)]
    private static Result<IWaitEvaluationMode> ModeOf<TOwner>(string ownerKind, WaitEvaluationLevelPayload level, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(level.Mode))
        {
            return Failure.From(WaitEvaluationLog<TOwner>.Refused(logger, "mode", "the level does not state its mode"));
        }

        var mode = WaitEvaluationModes.ByName(level.Mode);
        if (ReferenceEquals(mode, WaitEvaluationModes.NotFound))
        {
            return Failure.From(WaitEvaluationLog<TOwner>.Refused(logger, "mode", $"'{level.Mode}' is not one of {nameof(WaitEvaluationModes)}"));
        }

        return mode.Levels.Contains(ownerKind, StringComparer.Ordinal)
            ? Result<IWaitEvaluationMode>.Succeeded(mode)
            : Failure.From(WaitEvaluationLog<TOwner>.Refused(logger, "mode", $"the mode '{mode.Name}' cannot be stated by a {ownerKind}"));
    }
}
