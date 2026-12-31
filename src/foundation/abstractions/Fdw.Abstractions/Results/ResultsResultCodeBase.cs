using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// Base class of the result codes the results package itself declares (FDW-6060).
/// </summary>
/// <remarks>
/// Why a base and a collection for one code: a result code is reached through a collection, never through a static instance
/// (COLL0001, FDW025), as every other package reaches its named codes. The package's failure messages stay named message classes
/// (<see cref="UnstatedFailure"/> and its kind); this collection holds the codes a result carries, of which the cancelled code is the first.
/// </remarks>
[ExcludeFromCodeCoverage]
public abstract class ResultsResultCodeBase : ResultCodeBase
{
    /// <summary>The prefix of the codes of this package.</summary>
    private const string Prefix = "RESULTS";

    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected ResultsResultCodeBase()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResultsResultCodeBase"/> class from a categorized number.
    /// </summary>
    /// <param name="number">The code's number: its Id, its EventId and the digits of its Code.</param>
    /// <param name="name">The code's name in the collection.</param>
    /// <param name="severity">The code's severity.</param>
    /// <param name="messageTemplate">The code's message template.</param>
    /// <param name="isRetryable">Whether the operation that returned the code may be retried.</param>
    protected ResultsResultCodeBase(
        [TypeOptionId] int number,
        string name,
        IResultSeverity severity,
        string messageTemplate,
        bool isRetryable = false)
        : base(number, name, severity, messageTemplate, Prefix, isRetryable)
    {
    }
}
