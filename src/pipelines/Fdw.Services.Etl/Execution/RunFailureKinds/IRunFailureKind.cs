using Fdw.Collections;

namespace Fdw.Services.Etl.Execution;

/// <summary>A kind of failure that ended a pipeline run, by whether it is classified, whether it is a refusal and whether a threshold counts it, and how it is told in words.</summary>
public interface IRunFailureKind : ITypeOption<int, RunFailureKindBase>
{
    /// <summary>Gets whether a failure of this kind carries a coded failure message in a known category.</summary>
    bool Classified { get; }

    /// <summary>Gets whether a failure of this kind is a refusal by the state of something the run uses (the Refused category): not the pipeline's own fault.</summary>
    bool Refused { get; }

    /// <summary>
    /// Gets whether a failure threshold counts a run that ended this way (FDW-6065). A refusal is not counted, nor a category the platform says a threshold does not count,
    /// nor a cancel, which is not a failure.
    /// </summary>
    bool Counted { get; }

    /// <summary>Words a failure of this kind for the event's message.</summary>
    /// <param name="failure">The classification of the failure: its category, its code and whether the category is one the platform retries.</param>
    /// <returns>The sentence.</returns>
    string Describe(RunFailureClassification failure);
}
