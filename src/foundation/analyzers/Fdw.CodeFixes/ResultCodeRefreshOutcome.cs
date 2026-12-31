namespace Fdw.CodeFixes;

/// <summary>What the refresh did with a member whose written list names a moved number (FDW-6097).</summary>
public enum ResultCodeRefreshOutcome
{
    /// <summary>The recomputed list is the written list with the moved numbers replaced, and the line was rewritten.</summary>
    Rewritten,

    /// <summary>The recomputed list is the written list: nothing the member returns moved (another message that did not move carries the number).</summary>
    Unchanged,

    /// <summary>The line was not touched: the recomputed list differs for another reason, or cannot be worked out, or the list is not a line the refresh rewrites. The reason says which.</summary>
    LeftForAPerson,
}
