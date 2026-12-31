using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>What a refresh produced (FDW-6097).</summary>
public sealed class ResultCodeRefreshRunResult
{
    /// <summary>Initializes a new instance of the <see cref="ResultCodeRefreshRunResult"/> class.</summary>
    /// <param name="solution">The solution with the rewritten lines.</param>
    /// <param name="changed">The documents that changed.</param>
    /// <param name="members">Every member whose written list names a moved number, in file and line order.</param>
    public ResultCodeRefreshRunResult(Solution solution, IReadOnlyList<DocumentId> changed, IReadOnlyList<ResultCodeRefreshMember> members)
    {
        Solution = solution;
        Changed = changed;
        Members = members;
    }

    /// <summary>Gets the solution with the rewritten lines; the one handed in when nothing was rewritten.</summary>
    public Solution Solution { get; }

    /// <summary>Gets the documents the rewrite changed.</summary>
    public IReadOnlyList<DocumentId> Changed { get; }

    /// <summary>Gets every member whose written list names a moved number, with what was done.</summary>
    public IReadOnlyList<ResultCodeRefreshMember> Members { get; }
}
