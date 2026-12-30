using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Operations.Execution;

/// <summary>
/// Thrown when an operations hosted service cannot do its start work, so the host does not start (FDW-9110).
/// </summary>
/// <remarks>
/// <see cref="Messages"/> are the failure's own messages, already logged where they were made.
/// </remarks>
public sealed class OperationsStartRefusedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="OperationsStartRefusedException"/> class.</summary>
    public OperationsStartRefusedException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OperationsStartRefusedException"/> class.</summary>
    /// <param name="message">The exception's text.</param>
    public OperationsStartRefusedException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OperationsStartRefusedException"/> class.</summary>
    /// <param name="message">The exception's text.</param>
    /// <param name="innerException">What caused it.</param>
    public OperationsStartRefusedException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OperationsStartRefusedException"/> class.</summary>
    /// <param name="work">The hosted service whose start work failed.</param>
    /// <param name="refusal">The failure.</param>
    public OperationsStartRefusedException(string work, Result refusal)
        : base(string.Concat(work, " could not do its start work, so the host does not start: ", string.Join("; ", refusal.Messages.Select(static message => message.Message))))
    {
        Messages = refusal.Messages;
    }

    /// <summary>Gets the failure's messages; none for an exception made without them.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; } = [];
}
