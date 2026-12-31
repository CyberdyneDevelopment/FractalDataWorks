using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Protocols.Tds;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Hosting;

/// <summary>
/// The tabular result a request is answered with, sent while it is still being built.
/// </summary>
/// <remarks>
/// Tokens are written into <see cref="Payload"/>; once it holds more than the flush threshold, the whole
/// packets it fills are sent and only the remainder is kept. A large result set therefore never sits in
/// memory twice over, and the client starts reading rows while later ones are still being encoded.
/// </remarks>
public sealed class TdsResponse
{
    private readonly TdsMessageWriter _writer;
    private readonly int _flushThreshold;

    /// <summary>Initializes a new instance of the <see cref="TdsResponse"/> class.</summary>
    /// <param name="writer">The connection's message writer.</param>
    /// <param name="flushThreshold">How many buffered bytes trigger sending the packets they fill.</param>
    /// <param name="connectionToken">The connection's token, which writes honour.</param>
    public TdsResponse(TdsMessageWriter writer, int flushThreshold, CancellationToken connectionToken)
    {
        _writer = writer;
        _flushThreshold = flushThreshold;
        ConnectionToken = connectionToken;
        Payload = new TdsPayloadWriter(flushThreshold + writer.PacketSize);
    }

    /// <summary>Gets the payload tokens are written into.</summary>
    public TdsPayloadWriter Payload { get; }

    /// <summary>Gets a value indicating whether part of the response has already been sent.</summary>
    public bool Started { get; private set; }

    /// <summary>Gets the token of the connection, which every send of this response takes.</summary>
    public CancellationToken ConnectionToken { get; }

    /// <summary>Sends the whole packets the buffered tokens fill, once there are enough of them.</summary>
    /// <param name="cancellationToken">Cancels the send; pass <see cref="ConnectionToken"/>, a part sent in half breaks the stream.</param>
    /// <returns>Success, or the transport failure.</returns>
    [ReturnsResultCodes(70000, 90002, 91010)]
    public async Task<Result> Flush(CancellationToken cancellationToken = default)
    {
        if (Payload.Length < _flushThreshold)
            return Result.Succeeded();

        var sent = await _writer.WritePart(TdsPacketTypes.TabularResult, Payload.Written, endOfMessage: false, cancellationToken).ConfigureAwait(false);
        if (!sent.HasSucceeded(out var sentValue))
            return sent.PassUp();

        Payload.Discard(sentValue);
        Started = true;
        return Result.Succeeded();
    }

    /// <summary>Sends everything still buffered and ends the message.</summary>
    /// <param name="cancellationToken">Cancels the send; pass <see cref="ConnectionToken"/>, a part sent in half breaks the stream.</param>
    /// <returns>Success, or the transport failure.</returns>
    [ReturnsResultCodes(70000, 90002, 91010)]
    public async Task<Result> Complete(CancellationToken cancellationToken = default)
    {
        var sent = await _writer.WritePart(TdsPacketTypes.TabularResult, Payload.Written, endOfMessage: true, cancellationToken).ConfigureAwait(false);
        Payload.Clear();
        Started = false;
        return !sent.HasSucceeded(out _) ? sent.PassUp() : Result.Succeeded();
    }
}
