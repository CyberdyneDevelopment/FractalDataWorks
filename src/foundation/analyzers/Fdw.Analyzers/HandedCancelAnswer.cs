namespace Fdw.Analyzers;

/// <summary>What a method in source answers when a result parameter it is handed is a cancel (FDW-7870).</summary>
internal enum HandedCancelAnswer
{
    /// <summary>The body could not be read, or one of its returns the cancel reaches is a shape the reading does not know.</summary>
    Unknown,

    /// <summary>Every return the cancel reaches passes it up: the parameter itself, or a conversion of it that keeps a cancel a cancel.</summary>
    PassesUp,

    /// <summary>A return the cancel reaches builds a new failure: the cancel becomes a failure (FDW074).</summary>
    RebuildsAsFailure,

    /// <summary>A return the cancel reaches builds a new success: the cancel becomes a success (FDW075).</summary>
    RebuildsAsSuccess,
}
