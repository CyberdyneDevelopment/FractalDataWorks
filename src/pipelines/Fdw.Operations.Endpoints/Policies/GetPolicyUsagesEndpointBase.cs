using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>Lists the rules of the evaluations that fire a policy (FDW-9493).</summary>
public abstract class GetPolicyUsagesEndpointBase : Endpoint<PolicyIdRequest, PolicyUsagesResponse>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="GetPolicyUsagesEndpointBase"/> class.</summary>
    /// <param name="evaluations">The evaluations.</param>
    protected GetPolicyUsagesEndpointBase(IEvaluationConfigurationProvider evaluations)
    {
        _evaluations = evaluations;
    }

    /// <summary>Gets the permission the route needs.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/policies/{Id}/usages");
        Policies(ReadPolicy);
        Description(x => x.WithTags("policies"));
        Summary(s =>
        {
            s.Summary = "List the rules that fire a policy";
            s.Description = "The evaluations and the numbers of their rules that fire the policy with the Id, in evaluation name and rule order. A policy with any is not deleted.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(PolicyIdRequest req, CancellationToken ct)
    {
        var usages = await PolicyReads.Usages(_evaluations, req.Id, Logger.ForOwner<GetPolicyUsagesEndpointBase>(), ct).ConfigureAwait(false);
        if (!usages.HasSucceeded(out var usagesValue) || usagesValue is not { } rules)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(usages, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new PolicyUsagesResponse { Usages = rules }, ct).ConfigureAwait(false);
    }
}
