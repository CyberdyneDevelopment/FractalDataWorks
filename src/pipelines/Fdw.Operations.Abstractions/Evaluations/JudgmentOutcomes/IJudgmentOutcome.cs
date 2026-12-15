using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>What one judgment of an evaluation on a subject came to (FDW-9499), as its last judgment is kept and shown.</summary>
public interface IJudgmentOutcome : ITypeOption<int, IJudgmentOutcome>
{
}
