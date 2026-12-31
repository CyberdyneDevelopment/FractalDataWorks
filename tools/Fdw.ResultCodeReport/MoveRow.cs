using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>One row of the moves file: a message or a named result code, its old number and its new number (FDW-6097).</summary>
public sealed class MoveRow
{
    /// <summary>Initializes a new instance of the <see cref="MoveRow"/> class.</summary>
    /// <param name="kind">What the row moves.</param>
    /// <param name="assembly">The assembly that declares it.</param>
    /// <param name="type">The log class of a message, or the code class of a named code.</param>
    /// <param name="member">The log method; for a message only.</param>
    /// <param name="option">The option of the code; for a named code only.</param>
    /// <param name="documentationId">The documentation id of the log method when the file states it; it then names the message.</param>
    /// <param name="old">The old number.</param>
    /// <param name="newNumber">The new number.</param>
    /// <param name="reason">Why it moves.</param>
    public MoveRow(MoveKind kind, string assembly, string type, string? member, string? option, string? documentationId, int old, int newNumber, string reason)
    {
        Kind = kind;
        Assembly = assembly;
        Type = type;
        Member = member;
        Option = option;
        DocumentationId = documentationId;
        Old = old;
        New = newNumber;
        Reason = reason;
    }

    /// <summary>Gets what the row moves.</summary>
    public MoveKind Kind { get; }

    /// <summary>Gets the assembly that declares it.</summary>
    public string Assembly { get; }

    /// <summary>Gets the log class of a message, or the code class of a named code.</summary>
    public string Type { get; }

    /// <summary>Gets the log method of a message; null for a named code.</summary>
    public string? Member { get; }

    /// <summary>Gets the option of a named code; null for a message.</summary>
    public string? Option { get; }

    /// <summary>Gets the documentation id of the log method when the file states one; null otherwise.</summary>
    public string? DocumentationId { get; }

    /// <summary>Gets the old number.</summary>
    public int Old { get; }

    /// <summary>Gets the new number.</summary>
    public int New { get; }

    /// <summary>Gets why it moves.</summary>
    public string Reason { get; }

    /// <summary>The row as a name: <c>OrderLog.Moved</c> for a message, <c>RequestTimeoutCode (RequestTimeout)</c> for a named code.</summary>
    /// <returns>The name.</returns>
    public string Describe() => Kind == MoveKind.Message ? Type + "." + Member : Type + " (" + Option + ")";
}
