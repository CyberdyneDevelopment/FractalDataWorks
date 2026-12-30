using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// The caller's sign-ins were ended while this credential was being issued, so it is not given out (FDW-8503).
/// </summary>
/// <remarks>
/// A change to the caller's access ends the sign-ins they have. A credential whose access was read before that ending and issued after it
/// would keep the old access. Signing in again reads the new access. An endpoint answers it with a 409: the credentials presented were
/// not refused, and answering as if they were would send the caller looking at their password.
/// </remarks>
[TypeOption(typeof(AuthenticationResultCodes), "SignInOvertaken", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SignInOvertakenCode : AuthenticationResultCodeBase
{
    private const string Text = "Your access changed while you were signing in. Sign in again.";

    /// <summary>Initializes a new instance of the <see cref="SignInOvertakenCode"/> class.</summary>
    public SignInOvertakenCode()
        : base(41005, "SignInOvertaken",
            ResultSeverities.ByName("Warning"),
            "The sign-ins of this user were ended while a credential was being issued, so it was not given out",
            isRetryable: true)
    {
    }

    /// <inheritdoc/>
    public override string? FormatClientMessage(IResultDetails? details = null) => Text;
}
