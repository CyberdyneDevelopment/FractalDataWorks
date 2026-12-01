using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the kinds of evaluation (FDW-3948): for each, what it judges, the kind of subject it is attached to and the values a rule of it may name. Read from the EvaluationTypes
/// collection, so a new kind appears here without a change to this route or to a screen.
/// </summary>
public abstract class GetEvaluationTypesEndpointBase : EndpointWithoutRequest<EvaluationTypesResponse>
{
    /// <summary>Gets the policy a caller holds to read the types.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/evaluations/types");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s =>
        {
            s.Summary = "List the evaluation types";
            s.Description = "Each type names the kind of subject it is attached to and the fields a rule of it may name, each with the type of its value, its unit and what it says.";
        });
    }

    /// <inheritdoc />
    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(
            new EvaluationTypesResponse
            {
                Types = [.. EvaluationTypes.All()
                    .OrderBy(type => type.Name, System.StringComparer.Ordinal)
                    .Select(type => new EvaluationTypeResponse
                    {
                        Name = type.Name,
                        Description = type.Description,
                        SubjectKind = type.SubjectKind,
                        Parameters = [.. type.Parameters.Select(parameter => new EvaluationParameterResponse
                        {
                            Name = parameter.Name,
                            ValueType = parameter.ValueType.Name,
                            IsRequired = parameter.IsRequired,
                            IsList = parameter.IsList,
                            Description = parameter.Description,
                        })],
                        Fields = [.. type.Fields.Select(field => new EvaluationFieldResponse
                        {
                            Name = field.Name,
                            ValueType = field.ValueType.Name,
                            Unit = field.Unit,
                            Description = field.Description,
                            Operators = [.. field.Operators],
                        })],
                    })],
            },
            ct);
}
