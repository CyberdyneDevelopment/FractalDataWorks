using System.Collections.Generic;

namespace Fdw.CodeFixes;

/// <summary>One member whose written list names a moved number, and what the refresh did with it (FDW-6097).</summary>
/// <remarks>Why a class: the project targets netstandard2.0, which has no init accessors for a record.</remarks>
public sealed class ResultCodeRefreshMember
{
    /// <summary>Initializes a new instance of the <see cref="ResultCodeRefreshMember"/> class.</summary>
    /// <param name="name">The member's display name; a type's, for a list on a type.</param>
    /// <param name="project">The project the member is in.</param>
    /// <param name="filePath">The file the member is in.</param>
    /// <param name="line">The line of the member's name, from 1.</param>
    /// <param name="written">The list the member declares, as single codes and ranges joined by semicolons.</param>
    /// <param name="recomputed">The list worked out again from the source, in the same form; null when it could not be worked out.</param>
    /// <param name="outcome">What was done.</param>
    /// <param name="reason">Why the member was left for a person; null for any other outcome.</param>
    /// <param name="rewritten">The list the line holds after the rewrite; null when the line was not rewritten.</param>
    /// <param name="movedNumbers">The old numbers of the moves that the member's exact list names, in ascending order.</param>
    public ResultCodeRefreshMember(
        string name,
        string project,
        string filePath,
        int line,
        string written,
        string? recomputed,
        ResultCodeRefreshOutcome outcome,
        string? reason,
        string? rewritten,
        IReadOnlyList<int> movedNumbers)
    {
        Name = name;
        Project = project;
        FilePath = filePath;
        Line = line;
        Written = written;
        Recomputed = recomputed;
        Outcome = outcome;
        Reason = reason;
        Rewritten = rewritten;
        MovedNumbers = movedNumbers;
    }

    /// <summary>Gets the member's display name.</summary>
    public string Name { get; }

    /// <summary>Gets the project the member is in.</summary>
    public string Project { get; }

    /// <summary>Gets the file the member is in.</summary>
    public string FilePath { get; }

    /// <summary>Gets the line of the member's name, from 1.</summary>
    public int Line { get; }

    /// <summary>Gets the list the member declares.</summary>
    public string Written { get; }

    /// <summary>Gets the list worked out again; null when it could not be worked out.</summary>
    public string? Recomputed { get; }

    /// <summary>Gets what was done with the member.</summary>
    public ResultCodeRefreshOutcome Outcome { get; }

    /// <summary>Gets why the member was left for a person; null for any other outcome.</summary>
    public string? Reason { get; }

    /// <summary>Gets the list the line holds after the rewrite; null when the line was not rewritten.</summary>
    public string? Rewritten { get; }

    /// <summary>Gets the old numbers of the moves that the member's exact list names.</summary>
    public IReadOnlyList<int> MovedNumbers { get; }
}
