using System;
using System.Net.Http;
using Fdw.Results;

namespace Fdw.Services.Outbound;

/// <summary>
/// A request the host did not send, with the failure or the cancel that stopped it (FDW-10743).
/// </summary>
/// <remarks>Raised inside an HTTP message handler, where only an exception reaches the caller of the client.</remarks>
public abstract class RequestNotSentException : HttpRequestException
{
    /// <summary>Initializes a new instance of the <see cref="RequestNotSentException"/> class.</summary>
    /// <param name="refusal">The failure or the cancel; its last message is the exception's message.</param>
    protected RequestNotSentException(Result refusal)
        : base(refusal.CurrentMessage ?? string.Empty)
    {
        Refusal = refusal;
    }

    /// <summary>Initializes a new instance of the <see cref="RequestNotSentException"/> class.</summary>
    /// <param name="message">The message.</param>
    protected RequestNotSentException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RequestNotSentException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    protected RequestNotSentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RequestNotSentException"/> class.</summary>
    protected RequestNotSentException()
    {
    }

    /// <summary>Gets the failure or the cancel that stopped the request, or <see langword="null"/> when only a message was given.</summary>
    public Result? Refusal { get; }

    /// <summary>Finds the result that stopped a request: in the exception itself, or in one the HTTP stack wrapped.</summary>
    /// <param name="failure">The exception a request raised.</param>
    /// <returns>The failure or the cancel, or <see langword="null"/> when the exception carries none.</returns>
    public static Result? RefusalIn(Exception failure)
    {
        for (Exception? current = failure; current is not null; current = current.InnerException)
        {
            if (current is RequestNotSentException { Refusal: { } refusal })
                return refusal;
        }

        return null;
    }
}
