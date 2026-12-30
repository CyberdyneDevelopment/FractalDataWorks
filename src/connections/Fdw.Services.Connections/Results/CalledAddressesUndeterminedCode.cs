using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>
/// The addresses a connection would call could not be decided from its configuration (FDW-9221).
/// </summary>
/// <remarks>
/// The answer gates whether the platform administrator's list of allowed addresses admits the connection, so a configuration that does not say
/// enough -- an address that is not an absolute http or https address, or a configuration of another kind -- is refused rather than read as
/// "calls nothing". The reason says what is missing. HTTP 400.
/// </remarks>
[TypeOption(typeof(ConnectionsResultCodes), "CalledAddressesUndetermined", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CalledAddressesUndeterminedCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="CalledAddressesUndeterminedCode"/> class.</summary>
    public CalledAddressesUndeterminedCode()
        : base(20020, "CalledAddressesUndetermined",
            ResultSeverities.ByName("Error"),
            "The address connection '{name}' calls cannot be decided: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
