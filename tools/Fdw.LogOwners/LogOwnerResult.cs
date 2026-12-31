using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Fdw.LogOwners;

/// <summary>What a run came to.</summary>
/// <param name="Solution">The changed solution, in memory.</param>
/// <param name="Loggers">How many places of the first pass changed.</param>
/// <param name="Calls">How many places of the second pass changed.</param>
/// <param name="Left">What the run could not decide, one line each with its place.</param>
/// <param name="Errors">What does not compile in the changed solution, one line each with its place.</param>
public sealed record LogOwnerResult(Solution Solution, int Loggers, int Calls, IReadOnlyList<string> Left, IReadOnlyList<string> Errors);
