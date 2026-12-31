using System;
using System.IO;
using System.Net.Security;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Protocols.Tds;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Tds.Endpoints.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Tds.Endpoints.Hosting;

/// <summary>
/// One client connection, from its first byte to its close: the handshake, the login, then its requests in
/// order until the client leaves or the server stops.
/// </summary>
/// <remarks>
/// <para>
/// A reader runs beside the requests for the connection's whole life, because the client can send an
/// attention signal while a request is still being answered and expects it to stop that request. Every other
/// message waits its turn; requests are answered one at a time and in the order they arrived, as SQL Server
/// answers a connection without MARS.
/// </para>
/// <para>
/// The handshake and login must finish within <see cref="TdsEndpointOptions.LoginTimeout"/>. Anything the
/// connection cannot carry on from — a malformed message, a second login, a session that ended — closes it,
/// as SQL Server closes a connection it cannot continue.
/// </para>
/// </remarks>
public sealed class TdsConnection
{
    private readonly TdsEndpointOptions _options;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<TdsListener> _logger;
    private readonly TdsRequestDispatcher _dispatcher;

    /// <summary>Initializes a new instance of the <see cref="TdsConnection"/> class.</summary>
    /// <param name="options">The endpoint's options.</param>
    /// <param name="scopes">Creates the login's and each request's DI scope.</param>
    /// <param name="logger">The logger.</param>
    public TdsConnection(TdsEndpointOptions options, IServiceScopeFactory scopes, ILogger<TdsListener> logger)
    {
        _options = options;
        _scopes = scopes;
        _logger = logger;
        _dispatcher = new TdsRequestDispatcher(options, scopes, logger);
    }

    /// <summary>Serves a connection until it closes.</summary>
    /// <param name="network">The connection's stream; the caller keeps ownership of it.</param>
    /// <param name="sessionId">The SPID the connection is given.</param>
    /// <param name="stopping">The server's stopping token.</param>
    /// <returns>Why the connection ended.</returns>
    public async Task<string> Serve(Stream network, int sessionId, CancellationToken stopping)
    {
        using var login = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        login.CancelAfter(_options.LoginTimeout);

        var handshake = new TdsServerHandshake(_options.Certificate, _options.Identity.Version, _logger.ForOwner<TdsServerHandshake>());
        Result<SslStream> secured;
        try
        {
            secured = await handshake.Secure(network, login.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (login.IsCancellationRequested)
        {
            return "the handshake did not finish in time";
        }

        // Ended here, as every failure of this class is (FDW-10710): a client that cannot be served is answered by the end of its connection, and the log says why.
        if (!secured.HasSucceeded(out var securedValue))
        {
            secured.LogAndEnd(reason => TdsEndpointLog<TdsListener>.ConnectionStepFailed(_logger, sessionId, "the handshake", reason.Message));
            return "the handshake failed";
        }

        await using var tls = securedValue!;
        var writer = new TdsMessageWriter(tls, _logger.ForOwner<TdsMessageWriter>()) { SessionId = (ushort)sessionId };

        // Why a reader of its own: the login comes from someone not yet signed in, so it is bounded by what a
        // LOGIN7 can need, not by the larger limit a signed-in caller's batches get.
        var loginMessages = new TdsMessageReader(tls, Math.Min(Login7Request.LargestPayloadBytes, _options.MaximumMessageBytes), _logger.ForOwner<TdsMessageReader>());
        var session = await SignIn(loginMessages, writer, sessionId, login.Token).ConfigureAwait(false);
        if (!session.HasSucceeded(out var sessionValue))
        {
            session.LogAndEnd(reason => TdsEndpointLog<TdsListener>.ConnectionStepFailed(_logger, sessionId, "the login", reason.Message));
            return "the login did not complete";
        }

        try
        {
            return await Requests(new TdsMessageReader(tls, _options.MaximumMessageBytes, _logger.ForOwner<TdsMessageReader>()), writer, sessionValue!, stopping).ConfigureAwait(false);
        }
        finally
        {
            await CloseSession(sessionValue!, stopping).ConfigureAwait(false);
        }
    }

    // The platform session ends with the connection. A server that is stopping may not get to close it; it then ends
    // at its own expiry, which is logged rather than raised as a fault of the connection.
    private async Task CloseSession(TdsSession session, CancellationToken stopping)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var closed = await TdsSessionClosing.Close(
                scope.ServiceProvider.GetRequiredService<ISessionStore>(), session.SessionToken, session.SessionServiceName, stopping).ConfigureAwait(false);
            if (closed.IsSuccess)
                TdsEndpointLog<TdsListener>.SessionClosed(_logger, session.SessionId);
            else
                closed.LogAndEnd(reason => TdsEndpointLog<TdsListener>.SessionNotClosed(_logger, session.SessionId, reason.Message));
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            TdsEndpointLog<TdsListener>.SessionNotClosed(_logger, session.SessionId, "the server is stopping");
        }
    }

    [ReturnsResultCodes(20001, 20003, 50002, 70000, 90004, 91010, 90002)]
    private async Task<Result<TdsSession>> SignIn(TdsMessageReader reader, TdsMessageWriter writer, int sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var message = await reader.Read(cancellationToken).ConfigureAwait(false);
            if (!message.HasSucceeded(out var messageValue))
                return message.PassUp<TdsSession>();

            if (messageValue!.PacketType != TdsPacketTypes.Login7)
                return Failure.From(TdsEndpointLog<TdsListener>.NotSupported(_logger, $"a connection whose login is a 0x{messageValue.PacketType:X2} message"));

            var login = Login7Request.Parse(messageValue.Payload, _logger);
            if (!login.HasSucceeded(out var loginValue))
                return login.PassUp<TdsSession>();

            return await Answer(loginValue!, writer, sessionId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Failure.From(TdsEndpointLog<TdsListener>.NotSupported(_logger, "a login that did not finish in time"));
        }
    }

    [ReturnsResultCodes(50002, 70000, 91010, 90002)]
    private async Task<Result<TdsSession>> Answer(Login7Request login, TdsMessageWriter writer, int sessionId, CancellationToken cancellationToken)
    {
        TdsLoginOutcome outcome;
        await using (var scope = _scopes.CreateAsyncScope())
        {
            outcome = await new TdsLogin(_options, _logger).SignIn(login, scope.ServiceProvider, sessionId, cancellationToken).ConfigureAwait(false);
        }

        var payload = new TdsPayloadWriter(writer.PacketSize);
        if (outcome.Session is null)
        {
            foreach (var error in outcome.Errors)
                TdsTokenWriter.Message(payload, error, _options.Identity.ServerName);

            TdsTokenWriter.Done(payload, TdsTokenTypes.Done, TdsDoneStatus.Error, 0, 0);
            // A refusal the client was not sent passes up the transport failure, as the login response's does (FDW-8872).
            var refused = await writer.Write(TdsPacketTypes.TabularResult, payload.Written, cancellationToken).ConfigureAwait(false);
            return !refused.IsSuccess ? refused.PassUp<TdsSession>() : Failure.From(TdsEndpointLog<TdsListener>.SessionEnded(_logger, sessionId, "the login was refused"));
        }

        // The packet size agreed takes effect after the login response, which travels at the size in force.
        var packetSize = Math.Clamp(login.PacketSize, TdsMessageWriter.SmallestPacketSize, TdsMessageWriter.LargestPacketSize);
        TdsLoginResponse.Write(payload, outcome.Session, _options.Identity, outcome.TdsVersion, packetSize, login.HasFeatureExtension);
        var sent = await writer.Write(TdsPacketTypes.TabularResult, payload.Written, cancellationToken).ConfigureAwait(false);
        if (!sent.IsSuccess)
            return sent.PassUp<TdsSession>();

        writer.PacketSize = packetSize;
        return Result<TdsSession>.Succeeded(outcome.Session);
    }

    private async Task<string> Requests(TdsMessageReader reader, TdsMessageWriter writer, TdsSession session, CancellationToken stopping)
    {
        var gate = new AttentionGate();
        // Why two: a client without MARS waits for each answer, so at most one request waits behind the one
        // running, with an attention after it. A client that keeps sending is held at the socket, not in memory.
        var inbox = Channel.CreateBounded<TdsMessage>(new BoundedChannelOptions(2)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var reading = Read(reader, inbox.Writer, gate, session.SessionId, closing.Token);
        string reason;
        try
        {
            reason = await Answer(inbox.Reader, writer, session, gate, closing.Token).ConfigureAwait(false);
        }
        finally
        {
            await closing.CancelAsync().ConfigureAwait(false);
        }

        var readerReason = await reading.ConfigureAwait(false);
        return reason.Length > 0 ? reason : readerReason;
    }

    // Reads every message the client sends. An attention cancels the request it interrupts; one that finds
    // none running goes in line, to be acknowledged on its own.
    private async Task<string> Read(TdsMessageReader reader, ChannelWriter<TdsMessage> inbox, AttentionGate gate, int sessionId, CancellationToken closing)
    {
        try
        {
            while (true)
            {
                var message = await reader.Read(closing).ConfigureAwait(false);
                if (!message.HasSucceeded(out var messageValue))
                {
                    message.LogAndEnd(reason => TdsEndpointLog<TdsListener>.ConnectionStepFailed(_logger, sessionId, "reading a message", reason.Message));
                    return "a message could not be read";
                }

                if (ReferenceEquals(messageValue, TdsMessage.Closed))
                    return "the client closed the connection";

                if (messageValue!.PacketType == TdsPacketTypes.Attention && gate.Signal())
                    continue;

                await inbox.WriteAsync(messageValue, closing).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            return "the connection was closed";
        }
        finally
        {
            inbox.TryComplete();
        }
    }

    private async Task<string> Answer(ChannelReader<TdsMessage> inbox, TdsMessageWriter writer, TdsSession session, AttentionGate gate, CancellationToken closing)
    {
        try
        {
            await foreach (var message in inbox.ReadAllAsync(closing).ConfigureAwait(false))
            {
                var answered = message.PacketType == TdsPacketTypes.Attention
                    ? await Acknowledge(writer, closing).ConfigureAwait(false)
                    : await AnswerRequest(message, writer, session, gate, closing).ConfigureAwait(false);
                if (!answered.IsSuccess)
                {
                    answered.LogAndEnd(reason => TdsEndpointLog<TdsListener>.ConnectionStepFailed(_logger, session.SessionId, "answering a request", reason.Message));
                    return "a request could not be answered";
                }
            }

            return string.Empty;
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            return "the server is stopping";
        }
    }

    [ReturnsResultCodes(50002, 70000, 90002, 91010)]
    private async Task<Result> AnswerRequest(TdsMessage message, TdsMessageWriter writer, TdsSession session, AttentionGate gate, CancellationToken closing)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(closing);
        gate.Begin(request);
        Result<bool> answered;
        bool attended;
        try
        {
            answered = await _dispatcher.Answer(message, session, writer, request.Token, closing).ConfigureAwait(false);
        }
        finally
        {
            attended = gate.End();
        }

        if (!answered.HasSucceeded(out var answeredValue))
            return answered.PassUp();

        // An attention that arrived after the request's last cancellation check still needs its acknowledgement.
        return attended && !answeredValue
            ? await Acknowledge(writer, closing).ConfigureAwait(false)
            : Result.Succeeded();
    }

    [ReturnsResultCodes(70000, 90002, 91010)]
    private static async Task<Result> Acknowledge(TdsMessageWriter writer, CancellationToken closing)
    {
        var payload = new TdsPayloadWriter(16);
        TdsTokenWriter.Done(payload, TdsTokenTypes.Done, TdsDoneStatus.Attention, 0, 0);
        return await writer.Write(TdsPacketTypes.TabularResult, payload.Written, closing).ConfigureAwait(false);
    }
}
