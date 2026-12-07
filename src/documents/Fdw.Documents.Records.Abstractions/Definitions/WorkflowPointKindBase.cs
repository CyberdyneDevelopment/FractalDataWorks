using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>The base of the options of <see cref="WorkflowPointKinds"/> (FDW-9034).</summary>
[ExcludeFromCodeCoverage]
public abstract class WorkflowPointKindBase : TypeOptionBase<WorkflowPointKindBase>, IWorkflowPointKind
{
    /// <summary>Initializes the sentinel the collection answers for an unknown name.</summary>
    protected WorkflowPointKindBase()
        : base(0, "NotFound")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkflowPointKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="description">What the kind is.</param>
    protected WorkflowPointKindBase(string name, string description)
        : base(name, $"WorkflowPointKinds:{name}", name, description, "WorkflowPointKind")
    {
    }
}
