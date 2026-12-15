using System.Collections.Generic;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// One RFC 9396 authorization detail: its <c>type</c> and the common fields it carries (section 2). A field the detail does not carry is empty.
/// </summary>
public sealed class AuthorizationDetail
{
    /// <summary>The wire name of the <c>type</c> member.</summary>
    public const string TypeMember = "type";

    /// <summary>Initializes a new instance of the <see cref="AuthorizationDetail"/> class.</summary>
    /// <param name="type">The detail's type, a name in <see cref="AuthorizationDetailTypes"/>.</param>
    /// <param name="locations">The <c>locations</c> member.</param>
    /// <param name="actions">The <c>actions</c> member.</param>
    /// <param name="datatypes">The <c>datatypes</c> member.</param>
    /// <param name="identifiers">The <c>identifiers</c> member.</param>
    /// <param name="privileges">The <c>privileges</c> member.</param>
    public AuthorizationDetail(
        string type,
        IReadOnlyList<string> locations,
        IReadOnlyList<string> actions,
        IReadOnlyList<string> datatypes,
        IReadOnlyList<string> identifiers,
        IReadOnlyList<string> privileges)
    {
        Type = type;
        Locations = locations;
        Actions = actions;
        Datatypes = datatypes;
        Identifiers = identifiers;
        Privileges = privileges;
    }

    /// <summary>Gets the detail's type.</summary>
    public string Type { get; }

    /// <summary>Gets the <c>locations</c> member.</summary>
    public IReadOnlyList<string> Locations { get; }

    /// <summary>Gets the <c>actions</c> member.</summary>
    public IReadOnlyList<string> Actions { get; }

    /// <summary>Gets the <c>datatypes</c> member.</summary>
    public IReadOnlyList<string> Datatypes { get; }

    /// <summary>Gets the <c>identifiers</c> member.</summary>
    public IReadOnlyList<string> Identifiers { get; }

    /// <summary>Gets the <c>privileges</c> member.</summary>
    public IReadOnlyList<string> Privileges { get; }
}
