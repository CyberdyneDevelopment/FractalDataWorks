using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Notifications.Results;

/// <summary>
/// The addresses a notification channel would call cannot be decided from its configuration (FDW-9245).
/// </summary>
/// <remarks>
/// Raised when a channel states an address that is not an absolute address of the kind the channel calls (an http or https address for a
/// Teams or webhook channel, a host and port for an e-mail channel), or when the configuration is not the channel type's own. The message
/// states the reason and never the address, which may carry a token. A validation code, because only those carry their reason to the caller
/// (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(NotificationResultCodes), "NotificationAddressUndetermined", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class NotificationAddressUndeterminedCode : NotificationResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="NotificationAddressUndeterminedCode"/> class.</summary>
    public NotificationAddressUndeterminedCode()
        : base(21005, "NotificationAddressUndetermined",
            ResultSeverities.ByName("Error"),
            "The addresses notification '{name}' would call cannot be decided: {reason}.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
