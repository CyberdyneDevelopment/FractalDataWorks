namespace Fdw.CodeFixes;

/// <summary>Where a row of the moves file stands in the source (FDW-6097); a fact for the report, never a reason to stop.</summary>
public enum RefreshRowState
{
    /// <summary>The message or code is found and carries the new number.</summary>
    Moved,

    /// <summary>The message or code is found and still carries the old number: it is not renumbered in this source yet.</summary>
    NotMovedYet,

    /// <summary>The message or code is found and carries neither number.</summary>
    OtherNumber,

    /// <summary>Nothing in the source matches the row.</summary>
    NotFound,

    /// <summary>More than one member matches the row, and none is picked: the candidates are named.</summary>
    Ambiguous,
}
