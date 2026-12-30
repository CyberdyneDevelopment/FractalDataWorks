using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>What a run of <see cref="ResultCodeSolver"/> worked out.</summary>
/// <remarks>
/// Why a class and not a record: the project targets netstandard2.0, which has no IsExternalInit for a record's init accessors.
/// </remarks>
internal sealed class SolvedLists
{
    public SolvedLists(ImmutableDictionary<Diagnostic, Diagnostic> solved, ImmutableArray<ResultCodeFixMember> members, ImmutableHashSet<Diagnostic> refused)
    {
        Solved = solved;
        Members = members;
        Refused = refused;
    }

    /// <summary>Gets the diagnostics of contract members (a member another type can replace or implement) the solver loaded and did not derive; the editor is not handed them, so it cannot write the analyzer's own body-only list for one.</summary>
    public ImmutableHashSet<Diagnostic> Refused { get; }

    /// <summary>Gets each diagnostic that was solved, by the diagnostic, with a copy that has the list as its Carried property.</summary>
    public ImmutableDictionary<Diagnostic, Diagnostic> Solved { get; }

    /// <summary>Gets what the run did with each method FDW066 reported, written or not, with what blocked the ones it did not write.</summary>
    public ImmutableArray<ResultCodeFixMember> Members { get; }
}
