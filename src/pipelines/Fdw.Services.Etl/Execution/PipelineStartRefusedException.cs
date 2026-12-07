using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Thrown from the <c>StartAsync</c> of a pipeline hosted service when the start work that needs the operational store failed, so the host does not start and does not listen (FDW-8827, FDW-9078).
/// </summary>
/// <remarks>
/// <c>IHostedService.StartAsync</c> cannot return a result, and the generic web host starts the server after every hosted service, so a start that does not finish stops the host before it
/// takes a request. <see cref="Messages"/> are the store's own messages, already logged where they were made; the text only names them for a reader of the host's failure.
/// </remarks>
public sealed class PipelineStartRefusedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PipelineStartRefusedException"/> class.</summary>
    public PipelineStartRefusedException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineStartRefusedException"/> class.</summary>
    /// <param name="message">What the exception says.</param>
    public PipelineStartRefusedException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineStartRefusedException"/> class.</summary>
    /// <param name="message">What the exception says.</param>
    /// <param name="innerException">What caused it.</param>
    public PipelineStartRefusedException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineStartRefusedException"/> class.</summary>
    /// <param name="work">The hosted service whose start work failed.</param>
    /// <param name="messages">The failure's messages, as the start work gave them.</param>
    public PipelineStartRefusedException(string work, IReadOnlyList<IGenericMessage> messages)
        : base(string.Concat(work, " could not do its start work, so the host does not start: ", string.Join("; ", messages.Select(message => message.Message))))
    {
        Messages = messages;
    }

    /// <summary>Gets the start work's failure messages; none for an exception made without them.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; } = [];
}
