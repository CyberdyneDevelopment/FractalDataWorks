using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Results;

/// <summary>
/// A recipient a caller stated is at a domain the platform administrator does not allow the host to send to (FDW-9245).
/// </summary>
/// <remarks>
/// Raised where the host would send a message to a recipient a caller stated (an escalation level's recipient, a notification's recipient)
/// and the platform administrator's list of allowed recipient domains does not list the recipient's domain, or lists none. The message
/// states the domain and never the list or the local part of the address. A validation code, because only those carry their reason to the
/// caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "RecipientDomainNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RecipientDomainNotAllowedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="RecipientDomainNotAllowedCode"/> class.</summary>
    public RecipientDomainNotAllowedCode()
        : base(20193, "RecipientDomainNotAllowed",
            ResultSeverities.ByName("Error"),
            "The domain '{domain}' is not one the platform administrator allows this host to send to. A platform administrator lists the recipient domains in the server setting '{setting}'; while it lists none, no recipient is allowed.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
