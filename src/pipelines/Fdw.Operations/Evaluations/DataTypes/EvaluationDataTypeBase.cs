using System.Text.Json.Nodes;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations;

/// <summary>Base class for the data types an evaluation's stored value text can state.</summary>
public abstract class EvaluationDataTypeBase : TypeOptionBase<EvaluationDataTypeBase>, IEvaluationDataType
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationDataTypeBase"/> class.</summary>
    /// <param name="name">The option name, the word a stored row names its data type by.</param>
    protected EvaluationDataTypeBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract object? Read(string text);

    /// <inheritdoc />
    public virtual JsonValue? Scalar(string text) => JsonValue.Create(text);
}
