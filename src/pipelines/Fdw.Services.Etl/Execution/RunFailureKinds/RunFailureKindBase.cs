using Fdw.Collections;

namespace Fdw.Services.Etl.Execution;

/// <summary>Base class for the kinds of failure that ended a pipeline run.</summary>
public abstract class RunFailureKindBase : TypeOptionBase<RunFailureKindBase>, IRunFailureKind
{
    /// <summary>Initializes a new instance of the <see cref="RunFailureKindBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="classified">Whether a failure of this kind carries a coded failure message in a known category.</param>
    /// <param name="refused">Whether a failure of this kind is a refusal by the state of something the run uses.</param>
    /// <param name="counted">Whether a failure threshold counts a run that ended this way.</param>
    protected RunFailureKindBase(string name, bool classified, bool refused, bool counted)
        : base(name)
    {
        Classified = classified;
        Refused = refused;
        Counted = counted;
    }

    /// <inheritdoc />
    public bool Classified { get; }

    /// <inheritdoc />
    public bool Refused { get; }

    /// <inheritdoc />
    public bool Counted { get; }

    /// <inheritdoc />
    public abstract string Describe(RunFailureClassification failure);
}
