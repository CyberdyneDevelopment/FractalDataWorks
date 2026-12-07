using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Results;

/// <summary>
/// A recipient a caller stated is not an address of the form local-part@domain, so its domain cannot be read (FDW-9245).
/// </summary>
/// <remarks>
/// The message states that the recipient is malformed and never the recipient itself, which may be a person's address. A validation code,
/// because only those carry their reason to the caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "RecipientAddressMalformed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RecipientAddressMalformedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="RecipientAddressMalformedCode"/> class.</summary>
    public RecipientAddressMalformedCode()
        : base(20192, "RecipientAddressMalformed",
            ResultSeverities.ByName("Error"),
            "A recipient is not an address of the form local-part@domain, so the domain it sends to cannot be read.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
