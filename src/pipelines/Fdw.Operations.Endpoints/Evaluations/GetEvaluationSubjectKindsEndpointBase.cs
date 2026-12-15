using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;
using Microsoft.AspNetCore.Http;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the kinds of subject an evaluation is attached to (FDW-9546), each with the evaluation types that can be attached there. Read from the EvaluationSubjectKinds and
/// EvaluationTypes collections, so the console's Evaluations panel shows a new kind or type without a change to a screen.
/// </summary>
public abstract class GetEvaluationSubjectKindsEndpointBase : EndpointWithoutRequest<EvaluationSubjectKindResponse[]>
{
    /// <summary>Gets the policy the route requires: any type's read permission.</summary>
    protected virtual string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/evaluations/subject-kinds");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s =>
        {
            s.Summary = "List the kinds of subject an evaluation is attached to";
            s.Description = "Each kind, as the subject routes state it, with the evaluation types that can be attached at it.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(
            [.. EvaluationSubjectKinds.All()
                .OrderBy(kind => kind.Name, System.StringComparer.Ordinal)
                .Select(kind => new EvaluationSubjectKindResponse
                {
                    Name = kind.Name,
                    Types = [.. EvaluationTypes.All().Values.Where(type => type.CanAttachAt(kind)).Select(type => type.Name).Order(System.StringComparer.Ordinal)],
                })],
            ct);
}
