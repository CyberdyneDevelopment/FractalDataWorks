using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Descriptions.Results;

/// <summary>
/// A system-owned description write was refused: the setting allows it, and the host registers no administrator role (<c>ISystemRoleConfiguration</c>, which
/// the authorization service type registers), so no caller can be judged a platform administrator (FDW-8411).
/// </summary>
[TypeOption(typeof(DescriptionsResultCodes), "SystemRolesNotRegistered", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SystemRolesNotRegisteredCode : DescriptionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="SystemRolesNotRegisteredCode"/> class.</summary>
    public SystemRolesNotRegisteredCode()
        : base(61405, "SystemRolesNotRegistered",
            ResultSeverities.ByName("Error"),
            "The setting {setting} is on, and this host registers no administrator role, so no caller can be judged a platform administrator; register the authorization service type or switch the setting off",
            isRetryable: false)
    {
    }
}
