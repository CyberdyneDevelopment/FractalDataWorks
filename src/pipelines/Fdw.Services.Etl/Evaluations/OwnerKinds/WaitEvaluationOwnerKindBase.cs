using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>Base class for the kinds of owner a wait evaluation level can have.</summary>
public abstract class WaitEvaluationOwnerKindBase : TypeOptionBase<WaitEvaluationOwnerKindBase>, IWaitEvaluationOwnerKind
{
    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationOwnerKindBase"/> class.</summary>
    /// <param name="name">The option name, the word a stored level names its owner's kind by.</param>
    protected WaitEvaluationOwnerKindBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules);
}
