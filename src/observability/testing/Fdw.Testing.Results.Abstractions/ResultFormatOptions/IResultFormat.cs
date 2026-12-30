using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results.Abstractions.ResultFormatOptions;

/// <summary>A kind of result file a run's scenario results are read from (FDW-9685): Cucumber Messages the first.</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IResultFormat : ITypeOption<int, ResultFormatBase>
{
    /// <summary>Gets the words a runner calls the format by: lower case, hyphenated.</summary>
    string Wording { get; }

    /// <summary>Reads a result file of this format whole.</summary>
    /// <param name="content">The file's text.</param>
    /// <param name="logger">The logger for the reader's messages.</param>
    /// <returns>What the file says, or a failure that says why it was refused.</returns>
    Result<RunReading> Read(string content, ILogger logger);
}
