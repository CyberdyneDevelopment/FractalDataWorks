using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The tenant the caller's user serves (FDW-8366), apart from the tenant it acts in: the identifier of the tenant its user states as its
/// audience. Absent when the user states none. It scopes no row; an application reads it to decide whom the caller acts for (TechCom's grants).
/// </summary>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[TypeOption(typeof(ClaimDefinitions), "audience")]
public sealed class AudienceClaim : ClaimDefinitionBase
{
    /// <summary>Initializes a new instance of the <see cref="AudienceClaim"/> class.</summary>
    public AudienceClaim() : base(name: "audience", isArray: false, isSessionBound: false, TokenDestinations.AccessToken) { }
}
