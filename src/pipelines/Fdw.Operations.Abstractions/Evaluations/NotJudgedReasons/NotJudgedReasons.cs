using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Why an evaluator could not judge a subject (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(NotJudgedReasonBase), typeof(INotJudgedReason), typeof(NotJudgedReasons))]
public abstract partial class NotJudgedReasons : TypeCollectionBase<NotJudgedReasonBase, INotJudgedReason>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
