using Fdw.Messages;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The notice a successful list read carries about the whole page (FDW-10803): something true of the answer that is not a failure, which the endpoint puts on the page
/// and the client reads.
/// </summary>
/// <remarks>
/// Its own message type, like a left-out member's, so it travels with the read through the list's result, the endpoint that answers it and the client that reads the
/// answer, and each reads the notice from <see cref="Notice"/> rather than from the message's text. The server settings list carries it when a description could not be
/// read and there is no search; no other list carries one.
/// </remarks>
public class ListNoticeMessage : GenericMessage
{
    /// <summary>Initializes a new instance of the <see cref="ListNoticeMessage"/> class.</summary>
    /// <param name="notice">The notice for the client.</param>
    /// <param name="code">The code of the cause.</param>
    public ListNoticeMessage(string notice, string? code)
        : base(MessageSeverity.Warning, notice, code)
    {
        Notice = notice;
    }

    /// <summary>Gets the notice for the client.</summary>
    public string Notice { get; }
}
