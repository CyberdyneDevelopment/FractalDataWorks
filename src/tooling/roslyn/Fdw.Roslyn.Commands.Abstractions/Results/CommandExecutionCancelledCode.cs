using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Roslyn.Commands.Abstractions.Results;

/// <summary>
/// Command execution was cancelled by its caller: the cancelled code (10010), returned through <c>Cancelled.From</c>, never as a
/// failure (FDW-6066).
/// </summary>
[TypeOption(typeof(RoslynResultCodes), "CommandExecutionCancelled", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CommandExecutionCancelledCode : RoslynResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandExecutionCancelledCode"/> class.
    /// </summary>
    public CommandExecutionCancelledCode()
        : base(10010, "CommandExecutionCancelled",
            ResultSeverities.ByName("Warning"),
            "Command execution was cancelled",
            isRetryable: false)
    {
    }
}
