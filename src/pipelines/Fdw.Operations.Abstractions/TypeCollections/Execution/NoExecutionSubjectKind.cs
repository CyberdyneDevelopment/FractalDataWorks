using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// No configuration of its own: a workflow, a project's node, a stage, a step, a task or a test. SubjectId is empty.
/// </summary>
[TypeOption(typeof(ExecutionSubjectKinds), "None", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class NoExecutionSubjectKind : ExecutionSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="NoExecutionSubjectKind"/> class.</summary>
    public NoExecutionSubjectKind()
        : base(name: "None", displayName: "None", takesSubject: false)
    {
    }
}
