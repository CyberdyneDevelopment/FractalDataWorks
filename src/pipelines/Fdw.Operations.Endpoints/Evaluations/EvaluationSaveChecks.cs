using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// What a create and a replace check before an evaluation is saved (FDW-9546), after its type read the configuration: each rule's policy can act on what the type judges,
/// the type's factory builds an evaluator from it (the type's own refusals of a value it read, such as no outcome or a pattern that is not a regular expression), and the
/// type's own check against the host.
/// </summary>
public static class EvaluationSaveChecks
{
    /// <summary>Checks a configuration the mapper built before it is saved.</summary>
    /// <param name="configuration">The configuration, of a type of EvaluationTypes.</param>
    /// <param name="policies">The policies the rules fire.</param>
    /// <param name="evaluators">Builds the evaluator of the configuration through its type's factory.</param>
    /// <param name="services">The services of the request, for the type's own check.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>Success; or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Check(
        IEvaluationImplementationConfiguration configuration,
        IPolicies policies,
        IEvaluationServiceProvider evaluators,
        IServiceProvider services,
        ILogger logger,
        CancellationToken ct)
    {
        var policed = await policies.CheckRules(
            EvaluationTypes.ByName(configuration.Implementation), configuration.Name, [.. configuration.Rules.OrderBy(rule => rule.Ordinal).Select(rule => rule.PolicyId)], ct)
            .ConfigureAwait(false);
        if (!policed.IsSuccess)
        {
            return policed;
        }

        var built = await evaluators.Get(configuration, ct).ConfigureAwait(false);
        return !built.HasSucceeded(out _)
            ? built.PassUp()
            : await EvaluationTypes.ByName(configuration.Implementation).Check(configuration, services, logger, ct).ConfigureAwait(false);
    }
}
