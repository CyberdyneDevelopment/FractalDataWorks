using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// The kinds of owner a wait evaluation level can have, named as <c>WaitEvaluationOwners</c> names them: <c>Server</c>, <c>Pipeline</c> and <c>Schedule</c>.
/// </summary>
/// <remarks>A stored level names its owner's kind by the option's name, matched exactly through <c>ByName</c>; a kind that matches none gets <c>NotFound</c>, whose owner the read does not look for.</remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WaitEvaluationOwnerKindBase), typeof(IWaitEvaluationOwnerKind), typeof(WaitEvaluationOwnerKinds))]
public abstract partial class WaitEvaluationOwnerKinds : TypeCollectionBase<WaitEvaluationOwnerKindBase, IWaitEvaluationOwnerKind>
{
}
