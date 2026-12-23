using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The <c>rows</c> data type: the data table under the step, its first row the column names, as the rows a scratch container is given; read as a
/// <see cref="DataTestTable"/>.
/// </summary>
[TypeOption(typeof(DataTestParameterDataTypes), "rows")]
public sealed class RowsDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="RowsDataTestParameterDataType"/> class.</summary>
    public RowsDataTestParameterDataType() : base("rows") { }

    /// <inheritdoc />
    public override bool ReadsTable => true;

    /// <inheritdoc />
    /// <remarks>Rows are never in the step line.</remarks>
    public override bool CanCapture(string candidate) => false;

    /// <inheritdoc />
    public override IGenericResult<object> ReadText(string parameter, string text, ILogger logger)
        => GenericResult<object>.Failure(DataTestGrammarLog.TextNotRead(logger, parameter, Name));

    /// <inheritdoc />
    public override IGenericResult<object> ReadTable(string parameter, DataTestTable table, ILogger logger)
        => table.Rows.Count > 0
            ? GenericResult<object>.Success(table)
            : GenericResult<object>.Failure(DataTestGrammarLog.TableHasNoHeader(logger, parameter));
}
