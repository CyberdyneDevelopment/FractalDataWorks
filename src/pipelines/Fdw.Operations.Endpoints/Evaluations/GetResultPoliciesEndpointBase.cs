using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the consequences a rule can fire (FDW-3948), each with what a rule of it must state: an escalation policy, notification rules, or neither. Read from the
/// ResultPolicies collection, so the picker asks only for what the chosen consequence needs.
/// </summary>
public abstract class GetResultPoliciesEndpointBase : EndpointWithoutRequest<ResultPoliciesResponse>
{
    /// <summary>Gets the policy a caller holds to read the types.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/evaluations/result-policies");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s =>
        {
            s.Summary = "List the escalation types";
            s.Description = "Each type says what it does and whether a rule of it must name an escalation policy, notification rules, and whether it acts on the run.";
        });
    }

    /// <inheritdoc />
    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(
            new ResultPoliciesResponse
            {
                Types = [.. ResultPolicies.All()
                    .OrderBy(type => type.Name, System.StringComparer.Ordinal)
                    .Select(type => new ResultPolicyResponse
                    {
                        Name = type.Name,
                        Description = type.Description,
                        NeedsPolicy = type.NeedsPolicy,
                        NeedsNotificationRules = type.NeedsNotificationRules,
                        ActsOnRun = type.ActsOnRun,
                    })],
            },
            ct);
}
