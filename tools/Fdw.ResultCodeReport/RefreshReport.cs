using System.Collections.Generic;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>What a refresh run did, for the text and the JSON (FDW-6097).</summary>
public sealed class RefreshReport
{
    /// <summary>Gets the target that was loaded.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the include folders.</summary>
    public required IReadOnlyList<string> Include { get; init; }

    /// <summary>Gets the moves file.</summary>
    public required string Moves { get; init; }

    /// <summary>Gets how many projects were analysed.</summary>
    public required int ProjectsAnalysed { get; init; }

    /// <summary>Gets how many documents of the include folders were analysed.</summary>
    public required int DocumentsAnalysed { get; init; }

    /// <summary>Gets how many member lines were rewritten.</summary>
    public required int Rewritten { get; init; }

    /// <summary>Gets how many members whose list names a moved number were left for a person.</summary>
    public required int LeftForAPerson { get; init; }

    /// <summary>Gets how many members whose list names a moved number needed nothing.</summary>
    public required int Unchanged { get; init; }

    /// <summary>Gets each row of the moves file, with where it stands in the source and what it touched.</summary>
    public required IReadOnlyList<RefreshRowReport> Rows { get; init; }

    /// <summary>Gets every member whose list names a moved number, with what was done.</summary>
    public required IReadOnlyList<ResultCodeRefreshMember> Members { get; init; }

    /// <summary>Gets the findings of FDW065 on the loaded solution, by domain folder.</summary>
    public required IReadOnlyDictionary<string, int> Fdw065Before { get; init; }

    /// <summary>Gets the findings of FDW065 on the refreshed solution, by domain folder.</summary>
    public required IReadOnlyDictionary<string, int> Fdw065After { get; init; }

    /// <summary>Gets the files the refresh changed; they are on disk only when <see cref="Written"/> is true.</summary>
    public required IReadOnlyList<string> ChangedFiles { get; init; }

    /// <summary>Gets a value indicating whether the changed files were written. A run that refuses after the refresh has run still reports, and writes nothing.</summary>
    public required bool Written { get; init; }

    /// <summary>Gets why the run stopped, when it did; null for a run that wrote its files.</summary>
    public string? Refusal { get; init; }
}
