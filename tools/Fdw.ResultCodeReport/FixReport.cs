using System.Collections.Generic;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>What a run of the <c>fix</c> command did, for the text and the JSON (FDW-5794).</summary>
public sealed class FixReport
{
    /// <summary>Gets the target that was loaded.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the include folders.</summary>
    public required IReadOnlyList<string> Include { get; init; }

    /// <summary>Gets the rules that were run.</summary>
    public required IReadOnlyList<string> Rules { get; init; }

    /// <summary>Gets the contract-member policy, write or print.</summary>
    public required string ContractMembers { get; init; }

    /// <summary>Gets how many projects were analysed.</summary>
    public required int ProjectsAnalysed { get; init; }

    /// <summary>Gets how many documents of the include folders were analysed.</summary>
    public required int DocumentsAnalysed { get; init; }

    /// <summary>Gets the diagnostics before the fix, by rule and then by domain folder.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Before { get; init; }

    /// <summary>Gets the diagnostics the last pass found, which changed nothing, by rule and then by domain folder.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> After { get; init; }

    /// <summary>Gets the files the fix changed; they are on disk only when <see cref="Written"/> is true.</summary>
    public required IReadOnlyList<string> ChangedFiles { get; init; }

    /// <summary>Gets a value indicating whether the changed files were written. A run that refuses after the fix has run still reports, and writes nothing.</summary>
    public required bool Written { get; init; }

    /// <summary>Gets why the run stopped, when it did; null for a run that wrote its files.</summary>
    public string? Refusal { get; init; }

    /// <summary>Gets the diagnostics other than FDW066 that the last pass found, one line each with the rule, the place and the message.</summary>
    public required IReadOnlyList<string> Residual { get; init; }

    /// <summary>Gets each method FDW066 reported, written or not.</summary>
    public required IReadOnlyList<ResultCodeFixMember> Members { get; init; }
}
