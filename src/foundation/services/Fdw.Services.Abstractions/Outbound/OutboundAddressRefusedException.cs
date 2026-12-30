using System;
using Fdw.Results;

namespace Fdw.Services.Outbound;

/// <summary>
/// The host did not connect to an address because the platform administrator does not allow it (FDW-9221).
/// </summary>
/// <remarks>
/// Raised inside the connect step of a request, where only an exception can reach the caller of the client. It carries the refusal's own
/// message, which states the address and never the list, and the request is not sent. A refusal of the list or of a connection's own address
/// carries its result (<see cref="RequestNotSentException.Refusal"/>), so the code that sent the request answers with the refusal's code and status and not with the
/// text of an exception.
/// </remarks>
public sealed class OutboundAddressRefusedException : RequestNotSentException
{
    /// <summary>Initializes a new instance of the <see cref="OutboundAddressRefusedException"/> class.</summary>
    /// <param name="refusal">The failed result of the check that refused the address; its message is the exception's message.</param>
    public OutboundAddressRefusedException(Result refusal)
        : base(refusal)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OutboundAddressRefusedException"/> class.</summary>
    /// <param name="message">The refusal's message.</param>
    public OutboundAddressRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OutboundAddressRefusedException"/> class.</summary>
    /// <param name="message">The refusal's message.</param>
    /// <param name="innerException">The failure that caused it.</param>
    public OutboundAddressRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OutboundAddressRefusedException"/> class.</summary>
    public OutboundAddressRefusedException()
    {
    }
}
