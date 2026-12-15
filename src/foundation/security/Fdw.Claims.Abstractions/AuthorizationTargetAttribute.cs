using System;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// Declares that a request property holds what its route acts on, and which RFC 9396 detail type (a name in <see cref="AuthorizationDetailTypes"/>)
/// reaches it (FDW-9650). A call is answered 403 before its handler runs unless the token's <c>authorization_details</c> hold, for each value the
/// property carries (each element of a collection), a detail of that type whose type <see cref="IAuthorizationDetailType.Reaches"/> it. A value the
/// request leaves empty is refused, and so is a token that carries no <c>authorization_details</c>. A request that declares nothing is not checked.
/// </summary>
/// <remarks>
/// On a property, <c>[AuthorizationTarget("tenant")]</c>; on a property of a request base class it is inherited by every request built on that base.
/// On a request class it declares a property the class inherits but does not own: <c>[AuthorizationTarget("tenant", Property = "TenantId")]</c>.
/// The type, and on a class the property, are checked when the endpoint registers: an unknown type, a property the class does not have or a property
/// that cannot be read as targets stops the host.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class AuthorizationTargetAttribute : Attribute
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationTargetAttribute"/> class.</summary>
    /// <param name="type">The detail type's name, as <see cref="AuthorizationDetailTypes"/> declares it.</param>
    public AuthorizationTargetAttribute(string type) => Type = type;

    /// <summary>Gets the detail type's name.</summary>
    public string Type { get; }

    /// <summary>
    /// Gets or sets, on a request class, the property that holds the target. Not set on a property, where the property itself holds it; a class
    /// declaration that does not set it is refused at registration.
    /// </summary>
    public string? Property { get; set; }

    /// <summary>
    /// Gets or sets the name of an option of <see cref="AuthorizationTargetKinds"/> that resolves the request's value into the values the detail type
    /// is matched against (FDW-9711): each value it resolves to must be reached, and a value that resolves to none is refused. Not set, the property
    /// is matched as it is; that is no resolution, not a default kind. A name that is not among the kinds stops the host at registration.
    /// </summary>
    public string? Kind { get; set; }

    /// <summary>
    /// Gets or sets whether the request may leave this target out (FDW-9716). Optional, a value that is null, empty or an empty collection is skipped,
    /// and a value the request does state is resolved and reached as always. Not optional, an empty value is refused. False unless the route states
    /// it; it is never inferred, for instance from a nullable property. A request whose every declared target is optional and empty declares nothing
    /// that needs checking, and the call is let through.
    /// </summary>
    public bool Optional { get; set; }
}
