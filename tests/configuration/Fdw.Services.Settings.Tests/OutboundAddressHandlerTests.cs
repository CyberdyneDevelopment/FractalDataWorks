using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-9221: a client built on the handler calls only addresses the platform administrator's list states, judged where the host connects. A listed
/// address is called; an address that is not listed is refused before anything is opened, whether it is written as a name or as an address literal,
/// and a name that resolves to a listed address but is not itself listed is refused. A redirect is not followed. The server here is a loopback
/// socket that counts the connections it is given, so "no request is sent" is read from the socket and not from the client.
/// </summary>
public sealed class OutboundAddressHandlerTests
{
    private static OutboundAddressPolicy Listing(string list)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings
            .Setup(s => s.Read<string>(SettingDefinitions.AllowedOutboundAddresses, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<string>>.Succeeded(StatedSetting<string>.Of(list)));
        return new OutboundAddressPolicy(NullLogger<OutboundAddressPolicy>.Instance, settings.Object);
    }

    private static HttpClient ClientOn(string list)
        => new(OutboundAddressHandlers.Create(Listing(list)), disposeHandler: true);

    // A one-answer HTTP server on a loopback port: it answers every connection with the response it is given and counts the connections.
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private int _connections;
        private string _lastRequest = string.Empty;

        public Server(string response)
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(() => Serve(response));
        }

        public int Port { get; }

        public int Connections => Volatile.Read(ref _connections);

        public string LastRequest => Volatile.Read(ref _lastRequest);

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Dispose();
            _stop.Dispose();
        }

        private async Task Serve(string response)
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var connection = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    Interlocked.Increment(ref _connections);
                    var stream = connection.GetStream();
                    var buffer = new byte[4096];
                    var read = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                    Volatile.Write(ref _lastRequest, Encoding.ASCII.GetString(buffer, 0, read));
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(response), _stop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException)
            {
            }
        }
    }

    private const string Ok = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task AListedAddressIsCalled()
    {
        using var server = new Server(Ok);
        using var client = ClientOn($"http://127.0.0.1:{server.Port}");

        var answer = await client.GetStringAsync($"http://127.0.0.1:{server.Port}/", TestContext.Current.CancellationToken);

        answer.ShouldBe("ok");
        server.Connections.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task NoListedAddressRefusesEveryAddressAndSendsNothing()
    {
        using var server = new Server(Ok);
        using var client = new HttpClient(OutboundAddressHandlers.Create(ListingNothing()), disposeHandler: true);

        var refused = await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetStringAsync($"http://127.0.0.1:{server.Port}/", TestContext.Current.CancellationToken));

        refused.Message.ShouldContain($"http://127.0.0.1:{server.Port}");
        server.Connections.ShouldBe(0);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    [InlineData("localhost")]   // a name that resolves to the listed address and is not itself listed
    [InlineData("127.0.0.2")]   // an address literal that is not listed
    public async Task AnAddressThatIsNotListedIsRefusedAndNothingIsSent(string host)
    {
        using var server = new Server(Ok);
        using var client = ClientOn($"http://127.0.0.1:{server.Port}");

        await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetStringAsync($"http://{host}:{server.Port}/", TestContext.Current.CancellationToken));

        server.Connections.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task ARedirectIsNotFollowedAndTheAddressItNamesIsNeverCalled()
    {
        using var elsewhere = new Server(Ok);
        using var server = new Server($"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{elsewhere.Port}/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var client = ClientOn($"http://127.0.0.1:{server.Port},http://127.0.0.1:{elsewhere.Port}");

        var answer = await client.GetAsync($"http://127.0.0.1:{server.Port}/", TestContext.Current.CancellationToken);

        answer.StatusCode.ShouldBe(HttpStatusCode.Found);
        elsewhere.Connections.ShouldBe(0);
    }

    // A client the way a connection's factory builds it: its base address, a credential header, and the marker that states its own address.
    private static HttpClient BoundClient(string list, Server own)
    {
        var client = ClientOn(list);
        client.BaseAddress = new Uri($"http://127.0.0.1:{own.Port}/");
        client.DefaultRequestHeaders.Add("Authorization", "Bearer secret-token");
        client.DefaultRequestHeaders.Add(OutboundAddressHandlers.BoundAddressHeader, $"http://127.0.0.1:{own.Port}/");
        return client;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    public async Task ARelativePathGoesToTheConnectionsOwnAddressAndTheMarkerIsNotSent()
    {
        using var own = new Server(Ok);
        using var client = BoundClient($"http://127.0.0.1:{own.Port}", own);

        var answer = await client.GetStringAsync("teams", TestContext.Current.CancellationToken);

        answer.ShouldBe("ok");
        own.LastRequest.ShouldContain("Authorization: Bearer secret-token");
        own.LastRequest.ShouldNotContain(OutboundAddressHandlers.BoundAddressHeader);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    public async Task AnAbsolutePathToAnUnlistedHostIsRefusedAndNoHeaderLeaves()
    {
        using var own = new Server(Ok);
        using var elsewhere = new Server(Ok);
        using var client = BoundClient($"http://127.0.0.1:{own.Port}", own);

        await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetStringAsync($"http://127.0.0.1:{elsewhere.Port}/steal", TestContext.Current.CancellationToken));

        elsewhere.Connections.ShouldBe(0);
        elsewhere.LastRequest.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    public async Task AnAbsolutePathToADifferentListedHostIsRefusedToo()
    {
        using var own = new Server(Ok);
        using var elsewhere = new Server(Ok);
        using var client = BoundClient($"http://127.0.0.1:{own.Port},http://127.0.0.1:{elsewhere.Port}", own);

        var refused = await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetStringAsync($"http://127.0.0.1:{elsewhere.Port}/steal", TestContext.Current.CancellationToken));

        refused.Message.ShouldContain($"http://127.0.0.1:{elsewhere.Port}");
        refused.Message.ShouldNotContain("secret-token");
        elsewhere.Connections.ShouldBe(0);
        elsewhere.LastRequest.ShouldNotContain("secret-token");

        // The refusal keeps its code (SERVICES-20191, a 400) for the code that sent the request to answer with.
        refused.Refusal.ShouldNotBeNull().Code.ShouldBeSameAs(Fdw.Services.Results.ServicesResultCodes.ByName("RequestLeavesConnectionAddress"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW9244")]
    public void ARefusalTheHttpStackWrappedIsFoundInsideItsException()
    {
        var refusal = Failure.From(Fdw.Services.Results.ServicesResultCodes.ByName("OutboundAddressNotAllowed"));
        var wrapped = new HttpRequestException("The SSL connection could not be established", new OutboundAddressRefusedException(refusal));

        // Why the refusal's parts and not the instance: the exception holds a Result, the struct over the Failure case, so the same instance cannot come back.
        var found = OutboundAddressRefusedException.RefusalIn(wrapped).ShouldNotBeNull();
        found.IsFailure.ShouldBeTrue();
        found.Code.ShouldBeSameAs(refusal.Code);
        found.Messages.ShouldBe(refusal.Messages);
        OutboundAddressRefusedException.RefusalIn(new HttpRequestException("connection refused")).ShouldBeNull();
        OutboundAddressRefusedException.RefusalIn(new OutboundAddressRefusedException("states only a message")).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW9244")]
    public async Task AnAbsoluteAddressOnTheConnectionsOwnOriginIsSent()
    {
        using var own = new Server(Ok);
        using var client = BoundClient($"http://127.0.0.1:{own.Port}", own);

        var answer = await client.GetStringAsync($"http://127.0.0.1:{own.Port}/other/path", TestContext.Current.CancellationToken);

        answer.ShouldBe("ok");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    public async Task ARequestThatStatesItsConnectionsAddressTwiceOrNotAsAnAddressIsRefused()
    {
        using var own = new Server(Ok);
        using var twice = BoundClient($"http://127.0.0.1:{own.Port}", own);
        twice.DefaultRequestHeaders.Add(OutboundAddressHandlers.BoundAddressHeader, "http://127.0.0.1:1/");

        await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => twice.GetStringAsync("teams", TestContext.Current.CancellationToken));

        using var notAnAddress = ClientOn($"http://127.0.0.1:{own.Port}");
        notAnAddress.BaseAddress = new Uri($"http://127.0.0.1:{own.Port}/");
        notAnAddress.DefaultRequestHeaders.Add(OutboundAddressHandlers.BoundAddressHeader, "not an address");

        await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => notAnAddress.GetStringAsync("teams", TestContext.Current.CancellationToken));

        own.Connections.ShouldBe(0);
    }

    private static OutboundAddressPolicy ListingNothing()
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings
            .Setup(s => s.Read<string>(SettingDefinitions.AllowedOutboundAddresses, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<string>>.Succeeded(StatedSetting<string>.Nothing));
        return new OutboundAddressPolicy(NullLogger<OutboundAddressPolicy>.Instance, settings.Object);
    }
}
