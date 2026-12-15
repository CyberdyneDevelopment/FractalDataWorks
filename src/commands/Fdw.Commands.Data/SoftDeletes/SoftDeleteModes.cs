using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>The ways a soft delete picks the rows it flags: <c>MarkerMatches</c>, <c>AbsentFromSource</c>, <c>FilterMatches</c>, <c>AbsentFromStage</c>, the sweep an <c>AbsentFromSource</c> load runs (FDW-4956), and <c>KeyMatches</c>, the rows of one member a configuration write closes or deletes, found by a seek (FDW-9487).</summary>
[TypeCollection(typeof(SoftDeleteModeBase), typeof(ISoftDeleteMode), typeof(SoftDeleteModes))]
[ExcludeFromCodeCoverage]
public abstract partial class SoftDeleteModes : TypeCollectionBase<SoftDeleteModeBase, ISoftDeleteMode>
{
}
