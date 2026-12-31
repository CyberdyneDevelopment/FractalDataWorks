using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The data type of a data test parameter (FDW-9686): what text it captures from a step line, and how it reads that text, or the step's data
/// table, into a value. Reading is pure: a name of a data set or a connection is read as a name, never resolved.
/// </summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IDataTestParameterDataType : ITypeOption<int, IDataTestParameterDataType>
{
    /// <summary>Gets whether the type reads the data table under a step rather than text in the step line.</summary>
    bool ReadsTable { get; }

    /// <summary>Whether <paramref name="candidate"/>, a run of the step text at a placeholder, can be a value of this type.</summary>
    /// <param name="candidate">The run of text.</param>
    /// <returns><see langword="true"/> when the run can be captured; reading it may still refuse it, naming why.</returns>
    /// <remarks>Why permissive: a run that is captured and then refused is told to the writer with the parameter's name; a run never captured
    /// leaves only "no phrase reads this".</remarks>
    bool CanCapture(string candidate);

    /// <summary>Reads the text captured for a parameter.</summary>
    /// <param name="parameter">The parameter's name, for the refusal.</param>
    /// <param name="text">The captured text.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The value, or the refusal naming the parameter.</returns>
    Result<object> ReadText(string parameter, string text, ILogger logger);

    /// <summary>Reads the data table under a step for a parameter.</summary>
    /// <param name="parameter">The parameter's name, for the refusal.</param>
    /// <param name="table">The data table.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The value, or the refusal naming the parameter.</returns>
    Result<object> ReadTable(string parameter, DataTestTable table, ILogger logger);
}
