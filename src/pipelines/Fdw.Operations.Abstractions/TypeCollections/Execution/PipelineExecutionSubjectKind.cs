using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// A pipeline: the item is a run of it, and SubjectId is the pipeline's Id.
/// </summary>
[TypeOption(typeof(ExecutionSubjectKinds), "Pipeline", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PipelineExecutionSubjectKind : ExecutionSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineExecutionSubjectKind"/> class.</summary>
    public PipelineExecutionSubjectKind()
        : base(name: "Pipeline", displayName: "Pipeline", takesSubject: true)
    {
    }
}
