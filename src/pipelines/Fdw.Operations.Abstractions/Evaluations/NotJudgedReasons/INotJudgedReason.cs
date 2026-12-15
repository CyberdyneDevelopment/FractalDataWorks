using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Why an evaluator could not judge a subject (FDW-9499). A subject not judged is neither a fire nor a clear.</summary>
public interface INotJudgedReason : ITypeOption<int, INotJudgedReason>
{
}
