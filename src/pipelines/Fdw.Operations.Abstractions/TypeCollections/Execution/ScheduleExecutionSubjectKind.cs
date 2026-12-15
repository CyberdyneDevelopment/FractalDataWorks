using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// A schedule: the item is a fire of it, and SubjectId is the schedule's Id.
/// </summary>
[TypeOption(typeof(ExecutionSubjectKinds), "Schedule", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ScheduleExecutionSubjectKind : ExecutionSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleExecutionSubjectKind"/> class.</summary>
    public ScheduleExecutionSubjectKind()
        : base(name: "Schedule", displayName: "Schedule", takesSubject: true)
    {
    }
}
