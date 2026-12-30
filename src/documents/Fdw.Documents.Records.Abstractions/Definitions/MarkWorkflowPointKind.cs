using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A mark a stage sets on a document: the value is the code of the mark.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkflowPointKinds), "Mark", RestrictToCurrentCompilation = true)]
public sealed class MarkWorkflowPointKind : WorkflowPointKindBase
{
    /// <summary>Initializes a new instance of the <see cref="MarkWorkflowPointKind"/> class.</summary>
    public MarkWorkflowPointKind()
        : base("Mark", "A mark a stage sets on a document: the value is the code of the mark.")
    {
    }
}
