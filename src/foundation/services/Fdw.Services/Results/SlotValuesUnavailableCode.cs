using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Results;

/// <summary>
/// A configuration states a slot placeholder in a field it declares, and its domain has nothing to fill it with (FDW-8433).
/// </summary>
[TypeOption(typeof(ServicesResultCodes), "SlotValuesUnavailable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SlotValuesUnavailableCode : ServicesResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SlotValuesUnavailableCode"/> class.
    /// </summary>
    public SlotValuesUnavailableCode()
        : base(61090, "SlotValuesUnavailable",
            ResultSeverities.ByName("Error"),
            "'{Identifier}' states a slot placeholder in a field its configuration declares, and the provider '{Provider}' has nothing to fill it with: register the configuration gateway, which registers ISlotValues, and a domain that builds such configurations takes it",
            isRetryable: false)
    {
    }
}
