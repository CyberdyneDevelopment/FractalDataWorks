namespace Fdw.CodeFixes;

/// <summary>What a row of the moves file moves (FDW-6097).</summary>
public enum MoveKind
{
    /// <summary>A logged message: its number is its EventId.</summary>
    Message,

    /// <summary>A named result code: its number is the Id of the option that declares it.</summary>
    NamedCode,
}
