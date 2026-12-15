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
    /// <param name="ownerKind">Whether the owner is the server, a pipeline or a schedule.</param>
    /// <param name="level">The level as the API states it.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a refusal naming the member and what is wrong with it.</returns>
    public static IGenericResult Check(string ownerKind, WaitEvaluationLevelPayload level, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return GenericResult.Failure(WaitEvaluationLog.OwnerKindRequired(logger));

        var mode = ModeOf(ownerKind, level, logger);
        return mode.IsFailure ? mode : GenericResult.Success();
    }

    private static IGenericResult<IWaitEvaluationMode> ModeOf(string ownerKind, WaitEvaluationLevelPayload level, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(level.Mode))
        {
            return GenericResult<IWaitEvaluationMode>.Failure(WaitEvaluationLog.Refused(logger, "mode", "the level does not state its mode"));
        }

        var mode = WaitEvaluationModes.ByName(level.Mode);
        if (ReferenceEquals(mode, WaitEvaluationModes.NotFound))
        {
            return GenericResult<IWaitEvaluationMode>.Failure(WaitEvaluationLog.Refused(logger, "mode", $"'{level.Mode}' is not one of {nameof(WaitEvaluationModes)}"));
        }

        return mode.Levels.Contains(ownerKind, StringComparer.Ordinal)
            ? GenericResult<IWaitEvaluationMode>.Success(mode)
            : GenericResult<IWaitEvaluationMode>.Failure(WaitEvaluationLog.Refused(logger, "mode", $"the mode '{mode.Name}' cannot be stated by a {ownerKind}"));
    }
}
