using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Results;

/// <summary>
/// Authorization details that this platform stored or granted cannot be read.
/// </summary>
/// <remarks>
/// The reader's own refusal says what a caller sent wrong (400). Here the caller sent nothing wrong: it is this host's fault, answered with a 5xx.
/// </remarks>
[TypeOption(typeof(AuthenticationResultCodes), "AuthorizationDetailsUnreadable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class AuthorizationDetailsUnreadableCode : AuthenticationResultCodeBase
{
    private const string Text = "The authorization details held for this sign-in could not be read";

    /// <summary>Initializes a new instance of the <see cref="AuthorizationDetailsUnreadableCode"/> class.</summary>
    public AuthorizationDetailsUnreadableCode()
        : base(90002, "AuthorizationDetailsUnreadable",
            ResultSeverities.ByName("Error"),
            Text,
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => Text;
}
