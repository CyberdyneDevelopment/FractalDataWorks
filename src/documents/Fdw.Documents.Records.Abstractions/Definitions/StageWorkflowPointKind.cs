using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A workflow stage: the value is the code of the stage.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkflowPointKinds), "Stage", RestrictToCurrentCompilation = true)]
public sealed class StageWorkflowPointKind : WorkflowPointKindBase
{
    /// <summary>Initializes a new instance of the <see cref="StageWorkflowPointKind"/> class.</summary>
    public StageWorkflowPointKind()
        : base("Stage", "A workflow stage: the value is the code of the stage.")
    {
    }
}
