using Fdw.Collections.Attributes;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// An API key (an agent key or a personal access token). A key is made for one job, so what it may reach is what its authorization details state
/// (FDW-9646): a key with none reaches no declared target.
/// </summary>
[TypeOption(typeof(CredentialKinds), "ApiKey")]
public sealed class ApiKeyCredentialKind : CredentialKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ApiKeyCredentialKind"/> class.</summary>
    public ApiKeyCredentialKind() : base("ApiKey", ApiKeyAuthenticationSchemes.Prefix, detailsRequired: true) { }
}
