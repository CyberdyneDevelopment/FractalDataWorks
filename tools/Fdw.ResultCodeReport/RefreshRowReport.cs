using System.Collections.Generic;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>A row of the moves file in the report: where it stands in the source and how many members it touched (FDW-6097).</summary>
public sealed class RefreshRowReport
{
    /// <summary>Initializes a new instance of the <see cref="RefreshRowReport"/> class.</summary>
    /// <param name="describe">The row as a name.</param>
    /// <param name="old">The old number.</param>
    /// <param name="newNumber">The new number.</param>
    /// <param name="state">Where the row stands in the source.</param>
    /// <param name="candidates">The members that match an ambiguous row.</param>
    /// <param name="rewritten">How many members were rewritten for it.</param>
    /// <param name="leftForAPerson">How many members that named its old number were left for a person.</param>
    /// <param name="unchanged">How many members that named its old number needed nothing.</param>
    public RefreshRowReport(string describe, int old, int newNumber, RefreshRowState state, IReadOnlyList<string> candidates, int rewritten, int leftForAPerson, int unchanged)
    {
        Describe = describe;
        Old = old;
        New = newNumber;
        State = state;
        Candidates = candidates;
        Rewritten = rewritten;
        LeftForAPerson = leftForAPerson;
        Unchanged = unchanged;
    }

    /// <summary>Gets the row as a name.</summary>
    public string Describe { get; }

    /// <summary>Gets the old number.</summary>
    public int Old { get; }

    /// <summary>Gets the new number.</summary>
    public int New { get; }

    /// <summary>Gets where the row stands in the source.</summary>
    public RefreshRowState State { get; }

    /// <summary>Gets the members that match an ambiguous row; empty for any other state.</summary>
    public IReadOnlyList<string> Candidates { get; }

    /// <summary>Gets how many members were rewritten for the row: those whose list named its old number and whose recomputed list holds its new number.</summary>
    public int Rewritten { get; }

    /// <summary>Gets how many members whose list named the row's old number were left for a person; two rows that share an old number both count a member.</summary>
    public int LeftForAPerson { get; }

    /// <summary>Gets how many members whose list named the row's old number needed nothing.</summary>
    public int Unchanged { get; }
}
