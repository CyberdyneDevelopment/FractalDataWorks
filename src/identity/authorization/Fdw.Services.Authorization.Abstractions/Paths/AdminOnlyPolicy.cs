using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Authorization.Abstractions.Paths;

/// <summary>
/// Allows access only to the platform administrator — the admin role held while acting in the global
/// tenant. Use for sensitive paths like <c>AllProjects</c> that span all tenants.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PathAuthorizationPolicies), "AdminOnly")]
public sealed class AdminOnlyPolicy : PathAuthorizationPolicyBase
{
    /// <summary>Initializes the AdminOnly policy.</summary>
    public AdminOnlyPolicy() : base("AdminOnly") { }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Result<IPathAuthorizationDecision> Evaluate(string canonicalAddress, IRequestContext context)
    {
        if (context.IsPlatformAdmin)
            return Result<IPathAuthorizationDecision>.Succeeded(PathAuthorizationDecision.Allow(Name));

        return Result<IPathAuthorizationDecision>.Succeeded(PathAuthorizationDecision.Deny(Name, "Platform administrator required."));
    }
}
