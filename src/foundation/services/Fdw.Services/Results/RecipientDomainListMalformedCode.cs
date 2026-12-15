using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Results;

/// <summary>
/// The platform administrator's list of recipient domains has an entry that is not a domain (FDW-9245).
/// </summary>
/// <remarks>
/// The list is read whole: an entry that cannot be read refuses every recipient, so a typo never leaves the list narrower than the
/// administrator meant without a word. The message states the entry's position, never the entry or the list. HTTP 500: the host's own
/// setting is wrong, not the caller's request.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "RecipientDomainListMalformed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RecipientDomainListMalformedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="RecipientDomainListMalformedCode"/> class.</summary>
    public RecipientDomainListMalformedCode()
        : base(90191, "RecipientDomainListMalformed",
            ResultSeverities.ByName("Error"),
            "Entry {position} of the server setting '{setting}' is not a domain name (letters, digits, hyphens and dots, such as example.com), so no recipient is allowed until a platform administrator corrects it.",
            isRetryable: false)
    {
    }
}
