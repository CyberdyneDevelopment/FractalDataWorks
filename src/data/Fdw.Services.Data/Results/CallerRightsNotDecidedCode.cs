using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Data.Results;

/// <summary>
/// What the caller may do about the owner of a path or container could not be decided, because a read it needs failed (FDW-8015). It is never
/// answered as "may not": the read that asked fails.
/// </summary>
/// <remarks>The failure underneath is chained. HTTP 502, retryable.</remarks>
[TypeOption(typeof(DataServiceResultCodes), "CallerRightsNotDecided", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CallerRightsNotDecidedCode : DataServiceResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="CallerRightsNotDecidedCode"/> class.</summary>
    public CallerRightsNotDecidedCode()
        : base(71763, "CallerRightsNotDecided",
            ResultSeverities.ByName("Error"),
            "Your rights over {items} could not be decided: reading {read} failed",
            isRetryable: true)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
