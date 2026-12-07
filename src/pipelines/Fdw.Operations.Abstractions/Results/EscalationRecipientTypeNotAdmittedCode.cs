using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>
/// An escalation recipient is of a type that states no way to judge whether the host may send to it (FDW-9245).
/// </summary>
/// <remarks>
/// Raised for the unknown type and for any type that does not state how its recipient is judged: a recipient no type can judge is never sent
/// to. A validation code, because only those carry their reason to the caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(OperationsResultCodes), "EscalationRecipientTypeNotAdmitted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EscalationRecipientTypeNotAdmittedCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EscalationRecipientTypeNotAdmittedCode"/> class.</summary>
    public EscalationRecipientTypeNotAdmittedCode()
        : base(
            40191,
            "EscalationRecipientTypeNotAdmitted",
            ResultSeverities.ByName("Error"),
            "The escalation recipient type '{type}' states no way to judge whether the host may send to its recipient, so it is not sent to.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
