using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Results;

/// <summary>
/// No current row the reader can see has the cited member, so its tenant cannot be stated (FDW-8979). A not-found only: a citation that names no domain and a row that
/// states no tenant are <see cref="CitedMemberTenantUnavailableCode"/>, a fault of the host. No tenant is made up.
/// </summary>
[TypeOption(typeof(ServicesResultCodes), "CitedMemberTenantNotStated", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CitedMemberTenantNotStatedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="CitedMemberTenantNotStatedCode"/> class.</summary>
    public CitedMemberTenantNotStatedCode()
        : base(30002, "CitedMemberTenantNotStated",
            ResultSeverities.ByName("Error"),
            "No current row of '{container}' has the member '{id}', so its tenant cannot be stated: {reason}",
            isRetryable: false)
    {
    }
}
