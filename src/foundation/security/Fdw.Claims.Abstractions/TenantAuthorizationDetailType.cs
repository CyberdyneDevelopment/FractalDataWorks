using System;
using System.Linq;
using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The tenant a caller's credentials serve (FDW-8366, carried as RFC 9396 since FDW-9652), apart from the tenant it acts in: one identifier, the
/// tenant's id. It reaches a target that is that id.
/// </summary>
[TypeOption(typeof(AuthorizationDetailTypes), "tenant")]
public sealed class TenantAuthorizationDetailType : AuthorizationDetailTypeBase
{
    // The one member a tenant detail uses and requires (CA1861: a constant array is a field, not an argument built at each call).
    private static readonly string[] IdentifiersOnly = ["identifiers"];

    /// <summary>Initializes a new instance of the <see cref="TenantAuthorizationDetailType"/> class.</summary>
    public TenantAuthorizationDetailType()
        : base(name: "tenant", uses: IdentifiersOnly, requires: IdentifiersOnly) { }

    /// <inheritdoc />
    public override bool Reaches(AuthorizationDetail detail, string target)
        => detail.Identifiers.Any(id => string.Equals(id, target, StringComparison.OrdinalIgnoreCase));
}
