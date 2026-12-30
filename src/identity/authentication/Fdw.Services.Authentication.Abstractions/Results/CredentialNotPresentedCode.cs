using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// The request carried no credential for the flow to check (FDW-8575): no username or password, no token.
/// </summary>
/// <remarks>
/// A request that is incomplete, not a refusal of what was presented: nothing was checked. An endpoint answers it with a 400.
/// </remarks>
[TypeOption(typeof(AuthenticationResultCodes), "CredentialNotPresented", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CredentialNotPresentedCode : AuthenticationResultCodeBase
{
    private const string Text = "A credential is required to sign in";

    /// <summary>Initializes a new instance of the <see cref="CredentialNotPresentedCode"/> class.</summary>
    public CredentialNotPresentedCode()
        : base(20002, "CredentialNotPresented",
            ResultSeverities.ByName("Warning"),
            Text,
            isRetryable: false)
    {
    }

    /// <inheritdoc/>
    public override string? FormatClientMessage(IResultDetails? details = null) => Text;
}
