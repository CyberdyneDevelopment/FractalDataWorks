using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results.Abstractions.ResultFormatOptions;

/// <summary>Base for the kinds of result file a run's scenario results are read from. The collection, <c>ResultFormats</c>, is in Fdw.Testing.Results with its options.</summary>
public abstract class ResultFormatBase : TypeOptionBase<ResultFormatBase>, IResultFormat
{
    /// <summary>Initializes a new instance of the <see cref="ResultFormatBase"/> class.</summary>
    /// <param name="name">The format's name in the collection.</param>
    /// <param name="wording">The words a runner calls it by.</param>
    protected ResultFormatBase(string name, string wording)
        : base(name)
    {
        Wording = wording;
    }

    /// <inheritdoc />
    public string Wording { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<RunReading> Read(string content, ILogger logger);
}
