using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Operations.Endpoints.Fields;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the evaluation types (FDW-3948, FDW-9546): for each, the subjects it judges, the kinds it can be attached at, the members of its configuration and the values a rule of
/// it may name. Read from the EvaluationTypes collection, so a new type appears here without a change to this route or to a screen.
/// </summary>
public abstract class GetEvaluationTypesEndpointBase : EndpointWithoutRequest<EvaluationTypesResponse>
{
    /// <summary>Gets the policy the route requires: any type's read permission.</summary>
    protected virtual string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/evaluations/types");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s =>
        {
            s.Summary = "List the evaluation types";
            s.Description = "Each type states the subjects it judges, the kinds it can be attached at, the members its configuration takes and the fields a rule of it may name, each with its kind, the type of its value, its unit and what it says.";
        });
    }

    /// <inheritdoc />
    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(
            new EvaluationTypesResponse
            {
                Types = [.. EvaluationTypes.All().Values
                    .OrderBy(type => type.Name, System.StringComparer.Ordinal)
                    .Select(type => new EvaluationTypeResponse
                    {
                        Name = type.Name,
                        DisplayName = type.DisplayName,
                        Description = type.Description,
                        ReadPermission = Stated(type, EvaluationPermissions.Read),
                        WritePermission = Stated(type, EvaluationPermissions.Write),
                        DeletePermission = Stated(type, EvaluationPermissions.Delete),
                        Judges = [.. type.Judges.Select(subject => subject.Name)],
                        AttachesAt = [.. EvaluationSubjectKinds.All().Where(type.CanAttachAt).Select(kind => kind.Name).Order(System.StringComparer.Ordinal)],
                        ConfigurationFields = [.. type.ConfigurationFields.Select(field => new EvaluationConfigurationFieldResponse
                        {
                            Name = field.Name,
                            ValueType = field.ValueType.Name,
                            IsRequired = field.IsRequired,
                            Description = field.Description,
                            Choices = [.. field.Choices],
                            Kind = field.Kind.Name,
                            IsList = field.Kind.IsList,
                            Fields = ConfigurationMemberResponses.Of(field.Fields),
                            Reference = ConfigurationMemberResponses.Of(field.Reference),
                        })],
                        Fields = [.. type.Fields.Select(field => new EvaluationFieldResponse
                        {
                            Name = field.Name,
                            Kind = field.Kind.Name,
                            ValueType = field.ValueType.Name,
                            Unit = field.Unit,
                            Description = field.Description,
                            Operators = [.. field.Operators],
                        })],
                    })],
            },
            ct);

    // EvaluationTypes refuses at Register a type that states none, so there is always one to answer.
    private string Stated(IEvaluationType type, string setting)
    {
        var stated = EvaluationPermissions.Of(type, setting, Logger.ForOwner<GetEvaluationTypesEndpointBase>());
        if (stated.HasSucceeded(out var statedValue) && statedValue is not null)
        {
            return statedValue;
        }

        // The other types are still listed. EvaluationPermissions.Of has logged the type.
        stated.LogAndEnd(reason => reason);
        return string.Empty;
    }
}
