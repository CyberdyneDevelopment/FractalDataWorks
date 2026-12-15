using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Endpoints.Fields;
using Fdw.Operations.Policies;
using Microsoft.AspNetCore.Http;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>Lists the policy types (FDW-9493): each with the subjects it acts on, when it acts and the fields of its configuration.</summary>
public abstract class GetPolicyTypesEndpointBase : EndpointWithoutRequest<PolicyTypesResponse>
{
    /// <summary>Gets the permission the route needs.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/policies/types");
        Policies(ReadPolicy);
        Description(x => x.WithTags("policies"));
        Summary(s =>
        {
            s.Summary = "List the policy types";
            s.Description = "Each type a policy can be: the subjects it acts on, whether it acts when a rule fires or when a run is admitted, and the fields of its configuration.";
        });
    }

    /// <inheritdoc />
    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(
            new PolicyTypesResponse
            {
                Types = [.. PolicyTypes.All().Values
                    .OrderBy(type => type.Name, StringComparer.Ordinal)
                    .Select(type => new PolicyTypeResponse
                    {
                        Name = type.Name,
                        DisplayName = type.DisplayName,
                        Description = type.Description,
                        ActsOn = [.. type.ActsOn.Select(subject => subject.Name)],
                        ActsAt = type.ActsAt.Name,
                        ConfigurationFields = [.. type.ConfigurationFields.Select(field => new PolicyConfigurationFieldResponse
                        {
                            Name = field.Name,
                            ValueType = field.ValueType.Name,
                            IsRequired = field.IsRequired,
                            Description = field.Description,
                            Choices = field.Choices,
                            Kind = field.Kind.Name,
                            IsList = field.Kind.IsList,
                            Fields = ConfigurationMemberResponses.Of(field.Fields),
                            Reference = ConfigurationMemberResponses.Of(field.Reference),
                        })],
                    })],
            },
            ct);
}
