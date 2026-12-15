using System;
using System.Linq;
using Fdw.Claims.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// A detail type these tests declare that uses the <c>actions</c> member (FDW-9788): the project its identifiers name, and the actions it grants there.
/// FDW ships none that uses actions, so the tests declare one; <see cref="AuthorizationDetailTypeRegistration"/> registers it.
/// </summary>
public sealed class ProjectAuthorizationDetailType : AuthorizationDetailTypeBase
{
    private static readonly string[] IdentifiersAndActions = ["identifiers", "actions"];
    private static readonly string[] IdentifiersOnly = ["identifiers"];

    /// <summary>Initializes a new instance of the <see cref="ProjectAuthorizationDetailType"/> class.</summary>
    public ProjectAuthorizationDetailType()
        : base(name: "project", uses: IdentifiersAndActions, requires: IdentifiersOnly) { }

    /// <inheritdoc />
    public override bool Reaches(AuthorizationDetail detail, string target)
        => detail.Identifiers.Any(id => string.Equals(id, target, StringComparison.OrdinalIgnoreCase));
}
