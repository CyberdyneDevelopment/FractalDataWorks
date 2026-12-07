using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The failures a consequence answers when it cannot act (FDW-3936).</summary>
internal static class EscalationFailures
{
    /// <summary>The host registered no service for the consequence.</summary>
    /// <param name="firing">The rule that matched.</param>
    /// <param name="escalation">The consequence.</param>
    /// <param name="service">The service it needed.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult ServiceMissing(EscalationFiring firing, string escalation, string service, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationServiceMissing"),
            logger,
            ResultDetails.Create().With("Service", service).With("Escalation", escalation).With("Evaluation", firing.EvaluationName));

    /// <summary>The consequence acts on a run and the subject gave none.</summary>
    /// <param name="firing">The rule that matched.</param>
    /// <param name="escalation">The consequence.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult RunMissing(EscalationFiring firing, string escalation, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationRunMissing"),
            logger,
            ResultDetails.Create().With("Escalation", escalation).With("Evaluation", firing.EvaluationName));

    /// <summary>The consequence needs a policy and the rule names none.</summary>
    /// <param name="firing">The rule that matched.</param>
    /// <param name="escalation">The consequence.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult PolicyMissing(EscalationFiring firing, string escalation, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationPolicyMissing"),
            logger,
            ResultDetails.Create().With("Escalation", escalation).With("Evaluation", firing.EvaluationName));
}
