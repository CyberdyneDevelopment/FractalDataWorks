using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// The credential a caller presented was not accepted (FDW-8575): a wrong password, a user who is not there, a token that is missing its
/// proof, a subject bound to no local user.
/// </summary>
/// <remarks>
/// One refusal for every cause, with one text, so that the answer cannot say which it was: a caller who learned that the user exists, or
/// that the token's signature was the fault, would learn what to attack. The operator's message, which does name the cause, stays in the
/// result's chain and the log. An endpoint answers it with a 401.
/// </remarks>
[TypeOption(typeof(AuthenticationResultCodes), "CredentialRefused", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CredentialRefusedCode : AuthenticationResultCodeBase
{
    private const string Text = "The credential was not accepted";

    /// <summary>Initializes a new instance of the <see cref="CredentialRefusedCode"/> class.</summary>
    public CredentialRefusedCode()
        : base(50003, "CredentialRefused",
            ResultSeverities.ByName("Warning"),
            Text,
            isRetryable: false)
    {
    }

    /// <inheritdoc/>
    public override string? FormatClientMessage(IResultDetails? details = null) => Text;
}
