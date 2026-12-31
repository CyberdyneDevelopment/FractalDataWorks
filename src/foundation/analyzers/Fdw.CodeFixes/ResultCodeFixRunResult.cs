using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>What a run of the result-code fix produced (FDW-5794).</summary>
public sealed class ResultCodeFixRunResult
{
    /// <summary>Initializes a new instance of the <see cref="ResultCodeFixRunResult"/> class.</summary>
    /// <param name="solution">The solution with the edits made.</param>
    /// <param name="changed">The documents that changed.</param>
    /// <param name="members">Each method FDW066 reported.</param>
    /// <param name="notInSolution">How many diagnostics were in no document of the solution.</param>
    public ResultCodeFixRunResult(Solution solution, IReadOnlyList<DocumentId> changed, IReadOnlyList<ResultCodeFixMember> members, int notInSolution)
    {
        Solution = solution;
        Changed = changed;
        Members = members;
        NotInSolution = notInSolution;
    }

    /// <summary>Gets the solution with the edits made.</summary>
    public Solution Solution { get; }

    /// <summary>Gets the documents the edits changed.</summary>
    public IReadOnlyList<DocumentId> Changed { get; }

    /// <summary>Gets each method FDW066 reported, written or not.</summary>
    public IReadOnlyList<ResultCodeFixMember> Members { get; }

    /// <summary>Gets how many diagnostics were in no document of the solution; the run did not touch them.</summary>
    public int NotInSolution { get; }
}
