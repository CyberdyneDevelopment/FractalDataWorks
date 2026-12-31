using Fdw.Collections;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Base class for the data types of data test parameters. The type's name is <see cref="TypeOptionBase{TKey,T}.Name"/>. A type reads text unless it
/// overrides <see cref="ReadsTable"/> and <see cref="ReadTable"/>.
/// </summary>
public abstract class DataTestParameterDataTypeBase : TypeOptionBase<DataTestParameterDataTypeBase>, IDataTestParameterDataType
{
    /// <summary>Initializes a new instance of the <see cref="DataTestParameterDataTypeBase"/> class.</summary>
    /// <param name="name">The data type's name.</param>
    protected DataTestParameterDataTypeBase(string name) : base(name) { }

    /// <inheritdoc />
    public virtual bool ReadsTable => false;

    /// <inheritdoc />
    public abstract bool CanCapture(string candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<object> ReadText(string parameter, string text, ILogger logger);

    /// <inheritdoc />
    /// <remarks>A type that reads text refuses a table: the phrase that handed it one is declared wrong.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result<object> ReadTable(string parameter, DataTestTable table, ILogger logger)
        => Failure.From(DataTestGrammarLog<DataTestParameterDataTypeBase>.TableNotRead(logger.ForOwner<DataTestParameterDataTypeBase>(), parameter, Name));
}
