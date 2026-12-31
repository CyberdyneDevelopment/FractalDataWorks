using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// Thrown from the <c>StartAsync</c> of a WebMCP hosted service when the host's WebMCP settings could not be read or cannot be served, so the host does not start and does not listen (FDW-9110).
/// </summary>
/// <remarks>
/// <c>IHostedService.StartAsync</c> cannot return a result, and a web host starts its server after every other hosted service, so a start that does not finish stops the host before it
/// takes a request. <see cref="Messages"/> are the failure's own messages, already logged where they were made; the text repeats them for a reader of the host's failure.
/// </remarks>
public sealed class WebMcpStartRefusedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="WebMcpStartRefusedException"/> class.</summary>
    public WebMcpStartRefusedException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WebMcpStartRefusedException"/> class.</summary>
    /// <param name="message">The exception's text.</param>
    public WebMcpStartRefusedException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WebMcpStartRefusedException"/> class.</summary>
    /// <param name="message">The exception's text.</param>
    /// <param name="innerException">What caused it.</param>
    public WebMcpStartRefusedException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WebMcpStartRefusedException"/> class.</summary>
    /// <param name="work">The hosted service whose start work failed.</param>
    /// <param name="refusal">The failure or the cancel of the start work.</param>
    public WebMcpStartRefusedException(string work, Result refusal)
        : base(string.Concat(work, " could not do its start work, so the host does not start: ", string.Join("; ", refusal.Messages.Select(static message => message.Message))))
    {
        Messages = refusal.Messages;
    }

    /// <summary>Gets the start work's failure messages; none for an exception made without them.</summary>
    public IReadOnlyList<IGenericMessage> Messages { get; } = [];
}
