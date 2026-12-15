using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>What one judgment of an evaluation on a subject came to (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(JudgmentOutcomeBase), typeof(IJudgmentOutcome), typeof(JudgmentOutcomes))]
public abstract partial class JudgmentOutcomes : TypeCollectionBase<JudgmentOutcomeBase, IJudgmentOutcome>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
