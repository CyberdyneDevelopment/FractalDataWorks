using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A person, a role or an address a reminder rule names, on the wire: the kind travels as its name.</summary>
public sealed record DefinitionPrincipalPayload : IDefinitionPrincipal
{
    /// <summary>Gets the name of the kind, one of <see cref="PrincipalKinds"/>: Person, Role or Address.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <inheritdoc />
    public string Value { get; init; } = string.Empty;

    IPrincipalKind IDefinitionPrincipal.Kind => PrincipalKinds.ByName(Kind);

    /// <summary>Gets whether the kind is one the collection holds.</summary>
    /// <returns>True when <see cref="Kind"/> names a principal kind.</returns>
    public bool KindIsKnown() => !ReferenceEquals(PrincipalKinds.ByName(Kind), PrincipalKinds.NotFound);

    /// <summary>Copies a principal.</summary>
    /// <param name="principal">The principal.</param>
    /// <returns>The copy, or null for none.</returns>
    public static DefinitionPrincipalPayload? From(IDefinitionPrincipal? principal) =>
        principal is null ? null : new DefinitionPrincipalPayload { Kind = principal.Kind.Name, Value = principal.Value };

    /// <summary>Copies a list of principals.</summary>
    /// <param name="principals">The principals.</param>
    /// <returns>The copies.</returns>
    public static IReadOnlyList<DefinitionPrincipalPayload> From(IReadOnlyList<IDefinitionPrincipal> principals) =>
        principals.Select(principal => new DefinitionPrincipalPayload { Kind = principal.Kind.Name, Value = principal.Value }).ToList();
}
