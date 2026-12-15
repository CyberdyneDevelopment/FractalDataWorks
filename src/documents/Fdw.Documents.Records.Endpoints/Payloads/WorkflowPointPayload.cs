using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A point in a workflow, a mark or a stage, on the wire: the kind travels as its name.</summary>
public sealed record WorkflowPointPayload : IWorkflowPoint
{
    /// <summary>Gets the name of the kind, one of <see cref="WorkflowPointKinds"/>: Mark or Stage.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <inheritdoc />
    public string Code { get; init; } = string.Empty;

    IWorkflowPointKind IWorkflowPoint.Kind => WorkflowPointKinds.ByName(Kind);

    /// <summary>Gets whether the kind is one the collection holds.</summary>
    /// <returns>True when <see cref="Kind"/> names a workflow point kind.</returns>
    public bool KindIsKnown() => !ReferenceEquals(WorkflowPointKinds.ByName(Kind), WorkflowPointKinds.NotFound);

    /// <summary>Copies a point.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The copy.</returns>
    public static WorkflowPointPayload From(IWorkflowPoint point) => new() { Kind = point.Kind.Name, Code = point.Code };
}
