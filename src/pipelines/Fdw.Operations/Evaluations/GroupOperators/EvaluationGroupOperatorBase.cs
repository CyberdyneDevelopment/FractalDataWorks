using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>Base class for the ways a stored filter group combines what is in it.</summary>
public abstract class EvaluationGroupOperatorBase : TypeOptionBase<EvaluationGroupOperatorBase>, IEvaluationGroupOperator
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationGroupOperatorBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="word">The word a stored group names its operator by.</param>
    protected EvaluationGroupOperatorBase(string name, string word)
        : base(name)
    {
        Word = word;
    }

    /// <inheritdoc />
    [TypeLookup("ByWord")]
    public string Word { get; }

    /// <inheritdoc />
    public abstract LogicalOperator Logical { get; }
}
