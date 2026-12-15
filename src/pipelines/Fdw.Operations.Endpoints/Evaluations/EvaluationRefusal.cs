using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Builds the answer to an evaluation request that is refused (FDW-3948).</summary>
public static class EvaluationRefusal
{
    /// <summary>A refusal that names the evaluation and says why.</summary>
    /// <typeparam name="TValue">The type the request answers.</typeparam>
    /// <param name="evaluation">The evaluation's name.</param>
    /// <param name="reason">What is wrong with the request, naming the member.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult<TValue> Of<TValue>(string evaluation, string reason, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationInvalid"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Reason", reason)).ToNewResult<TValue>();
}
