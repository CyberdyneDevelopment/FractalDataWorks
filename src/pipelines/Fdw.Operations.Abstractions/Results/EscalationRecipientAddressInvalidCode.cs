using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>
/// An escalation recipient of the Webhook type is not an absolute http or https address (FDW-9245).
/// </summary>
/// <remarks>
/// The message never states the address, which may carry a token. A validation code, because only those carry
/// their reason to the caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(OperationsResultCodes), "EscalationRecipientAddressInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EscalationRecipientAddressInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EscalationRecipientAddressInvalidCode"/> class.</summary>
    public EscalationRecipientAddressInvalidCode()
        : base(
            40190,
            "EscalationRecipientAddressInvalid",
            ResultSeverities.ByName("Error"),
            "A recipient of the Webhook type is not an absolute http or https address.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
