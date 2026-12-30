using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Fields;

namespace Fdw.Operations.Endpoints.Fields;

/// <summary>Builds the answers that describe a configuration's members (FDW-9675), for the evaluation and the policy types routes alike.</summary>
public static class ConfigurationMemberResponses
{
    /// <summary>The answer for a member.</summary>
    /// <param name="member">The member.</param>
    /// <returns>Its description, with the descriptions of its own members.</returns>
    public static ConfigurationMemberResponse Of(ConfigurationMember member) =>
        new()
        {
            Name = member.Name,
            ValueType = member.ValueType.Name,
            IsRequired = member.IsRequired,
            Description = member.Description,
            Choices = [.. member.Choices],
            Kind = member.Kind.Name,
            IsList = member.Kind.IsList,
            Fields = Of(member.Fields),
            Reference = Of(member.Reference),
        };

    /// <summary>The answers for the members of an object.</summary>
    /// <param name="members">The members.</param>
    /// <returns>Their descriptions.</returns>
    public static IReadOnlyList<ConfigurationMemberResponse> Of(IEnumerable<ConfigurationMember> members) => [.. members.Select(Of)];

    /// <summary>The answer for what a field points at.</summary>
    /// <param name="reference">The reference, or null when the field points at nothing.</param>
    /// <returns>The reference's description; null when there is none.</returns>
    public static ConfigurationFieldReferenceResponse? Of(ConfigurationFieldReference? reference) =>
        reference is null
            ? null
            : new ConfigurationFieldReferenceResponse { Domain = reference.Domain.Name, Route = reference.Domain.Route, Types = [.. reference.Types] };
}
