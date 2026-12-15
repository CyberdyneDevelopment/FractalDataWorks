using System;
using System.Net.Http;
using Fdw.Results;

namespace Fdw.Services.Outbound;

/// <summary>
/// The host did not connect to an address because the platform administrator does not allow it (FDW-9221).
/// </summary>
/// <remarks>
/// Raised inside the connect step of a request, where only an exception can reach the caller of the client. It carries the refusal's own
/// message, which states the address and never the list, and the request is not sent. A refusal of the list or of a connection's own address
/// carries its result (<see cref="Refusal"/>), so the code that sent the request answers with the refusal's code and status and not with the
/// text of an exception.
/// </remarks>
public sealed class OutboundAddressRefusedException : HttpRequestException
{
    /// <summary>Initializes a new instance of the <see cref="OutboundAddressRefusedException"/> class.</summary>
    /// <param name="refusal">The failed result of the check that refused the address; its message is the exception's message.</param>
    public OutboundAddressRefusedException(IGenericResult refusal)
        : base(refusal.CurrentMessage ?? string.Empty)
    {
        Refusal = refusal;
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

    /// <summary>Gets the failed result of the check that refused the address, or <see langword="null"/> when the refusal states only a message.</summary>
    public IGenericResult? Refusal { get; }

    /// <summary>
    /// Finds the refusal of an outbound address in a failed request's exception: the exception itself, or the one the HTTP stack wrapped it in
    /// when the refusal came in the connect step.
    /// </summary>
    /// <param name="failure">The exception a request raised.</param>
    /// <returns>The failed result that refused the address, or <see langword="null"/> when the failure is not a refusal that carries one.</returns>
    public static IGenericResult? RefusalIn(Exception failure)
    {
        for (Exception? current = failure; current is not null; current = current.InnerException)
        {
            if (current is OutboundAddressRefusedException { Refusal: { } refusal })
                return refusal;
        }

        return null;
    }
}
