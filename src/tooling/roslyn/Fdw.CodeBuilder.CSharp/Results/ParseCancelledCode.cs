using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.CodeBuilder.CSharp.Results;

/// <summary>
/// Parse operation was cancelled by its caller: the cancelled code (10010), returned through <c>Cancelled.From</c>, never as a
/// failure (FDW-6066).
/// </summary>
[TypeOption(typeof(CodeBuilderCSharpResultCodes), "ParseCancelled", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ParseCancelledCode : CodeBuilderCSharpResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ParseCancelledCode"/> class.
    /// </summary>
    public ParseCancelledCode()
        : base(10010, "ParseCancelled",
            ResultSeverities.ByName("Warning"),
            "Parse operation was cancelled",
            isRetryable: true)
    {
    }
}
