namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>Someone or something a definition names (FDW-9034): a person, a role or an address.</summary>
public interface IDefinitionPrincipal
{
    /// <summary>Gets the kind of principal, one of <see cref="PrincipalKinds"/>.</summary>
    IPrincipalKind Kind { get; }

    /// <summary>Gets the principal: a user id for a person, a role code for a role, the address for an address.</summary>
    string Value { get; }
}
