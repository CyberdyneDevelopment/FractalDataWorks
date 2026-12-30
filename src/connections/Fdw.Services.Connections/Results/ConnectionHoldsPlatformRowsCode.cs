using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>The connection of a data store the platform keeps its own rows in was asked for, or stated in a data store, for a person's data (FDW-10819).</summary>
/// <remarks>The number puts the code in the Refused category (12): HTTP 409, and no failure counted against the pipeline that ran.</remarks>
[TypeOption(typeof(ConnectionsResultCodes), "ConnectionHoldsPlatformRows", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConnectionHoldsPlatformRowsCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionHoldsPlatformRowsCode"/> class.</summary>
    public ConnectionHoldsPlatformRowsCode()
        : base(120004, "ConnectionHoldsPlatformRows",
            ResultSeverities.ByName("Error"),
            "Connection '{name}' serves the data store the platform keeps its own rows in, and only the platform's services use it. Give your own data a connection of its own",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
