using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Results;

/// <summary>
/// The tenant of a cited member is unavailable (FDW-8979): the citation names no domain, or the member's row states no tenant or one that is not an identifier. A fault of
/// the host's data or declarations, not of the caller's input; no tenant is made up.
/// </summary>
[TypeOption(typeof(ServicesResultCodes), "CitedMemberTenantUnavailable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CitedMemberTenantUnavailableCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="CitedMemberTenantUnavailableCode"/> class.</summary>
    public CitedMemberTenantUnavailableCode()
        : base(90003, "CitedMemberTenantUnavailable",
            ResultSeverities.ByName("Error"),
            "The tenant of the member '{id}' of '{container}' is unavailable: {reason}",
            isRetryable: false)
    {
    }
}
