using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Schema.Clients;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Outbound;
using Fdw.Web.Http.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fdw.Web.Clients.Abstractions.Tests;

/// <summary>
/// FDW-9298: every client AddApiHttpClient registers sends the host's bearer token only to an address the platform administrator allows. The base
/// address is what a stored Http connection row states, so a row stored before the list, or written by a path its gate does not cover, is refused
/// when the client sends: no connection is opened and no Authorization header leaves.
/// </summary>
public sealed class ApiClientAllowedAddressTests
{
    private const string ClientName = "SchemaClient";

    private sealed class Token : IAccessTokenProvider
    {
        public Task<string?> GetAccessToken(CancellationToken cancellationToken = default) => Task.FromResult<string?>("host-token");
    }

    private sealed class Listing(Func<Uri, bool> allowed) : IOutboundAddressPolicy
    {
        public Task<IGenericResult> Check(Uri address, CancellationToken cancellationToken = default)
            => Task.FromResult(allowed(address)
                ? GenericResult.Success()
                : GenericResult.Failure(new GenericMessage("the address is not on the platform administrator's list")));

        public IGenericResult CheckBound(Uri connectionAddress, Uri requested) => GenericResult.Success();
    }

    /// <summary>A server on loopback that counts the connections it accepts and keeps the request it read.</summary>
    private sealed class Listener : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _accepting;

        public Listener()
        {
            _listener.Start();
            _accepting = Task.Run(Accept);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Accepted;

        public ConcurrentQueue<string> Requests { get; } = new();

        private async Task Accept()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var peer = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    Interlocked.Increment(ref Accepted);
                    var stream = peer.GetStream();
                    var buffer = new byte[8192];
                    var read = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                    Requests.Enqueue(Encoding.ASCII.GetString(buffer, 0, read));
                    await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            _listener.Stop();
            await _accepting.ConfigureAwait(false);
            _listener.Dispose();
            _stop.Dispose();
        }
    }

    private static ServiceProvider Host(string storedBaseUrl, Func<Uri, bool> allowed)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<IConnectionConfigurationProvider>(new ApiClientBaseUrlResolutionTests.StubConnections(ClientName, storedBaseUrl));
        builder.Services.AddSingleton<IAccessTokenProvider, Token>();
        builder.Services.AddSingleton<IOutboundAddressPolicy>(new Listing(allowed));
        new SchemaClientType().Configure(builder);
        return builder.Services.BuildServiceProvider();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9298")]
    public async Task AStoredRowThatStatesAnAddressNotOnTheListIsRefusedAndNoConnectionIsOpened()
    {
        await using var server = new Listener();
        using var provider = Host($"http://127.0.0.1:{server.Port}/", _ => false);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        var refused = await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetAsync("ping", TestContext.Current.CancellationToken));

        refused.Message.ShouldNotBeNullOrEmpty();
        server.Accepted.ShouldBe(0);
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9298")]
    public async Task AStoredRowThatStatesAListedAddressSendsTheRequestWithTheHostsToken()
    {
        await using var server = new Listener();
        using var provider = Host($"http://127.0.0.1:{server.Port}/", address => address.Host == "127.0.0.1" && address.Port == server.Port);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        using var response = await client.GetAsync("ping", TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue();
        server.Accepted.ShouldBe(1);
        server.Requests.TryPeek(out var request).ShouldBeTrue();
        request!.ShouldContain("Authorization: Bearer host-token");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9298")]
    public async Task AnAbsoluteAddressOnAnotherHostIsRefusedEvenWhenTheStoredRowIsListed()
    {
        await using var listed = new Listener();
        await using var other = new Listener();
        using var provider = Host($"http://127.0.0.1:{listed.Port}/", address => address.Port == listed.Port);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        await Should.ThrowAsync<OutboundAddressRefusedException>(
            () => client.GetAsync($"http://127.0.0.1:{other.Port}/ping", TestContext.Current.CancellationToken));

        other.Accepted.ShouldBe(0);
        other.Requests.ShouldBeEmpty();
    }

    // FDW-9322: a client's endpoint is the row the platform owns. A tenant that states a connection under a client's name does not change where the host sends, and does not make
    // the name ambiguous: the host asks for the platform's own row and the provider never offers it a tenant's. A read by name, which the system context answers with every tenant's
    // row of the name, is set to refuse here, so a host that read by name would send nothing.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9322")]
    public async Task ATenantsConnectionOfAClientsNameIsNotReadAndThePeerCallGoesToThePlatformsAddress()
    {
        await using var server = new Listener();
        var connections = new Mock<IConnectionConfigurationProvider>();
        var reader = connections.As<IPlatformOwnedReader<IConnectionImplementationConfiguration>>();
        reader
            .Setup(c => c.GetPlatformOwned(ClientName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(
                new HttpConnectionConfiguration { Name = ClientName, Domain = "Connection", Implementation = "Http", BaseUrl = $"http://127.0.0.1:{server.Port}/" }));
        connections
            .Setup(c => c.Get(ClientName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("the name is carried by more than one row")));
        using var provider = HostOver(connections.Object, _ => true);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        using var response = await client.GetAsync("ping", TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue();
        server.Accepted.ShouldBe(1);
        server.Requests.TryPeek(out var request).ShouldBeTrue();
        request!.ShouldContain("Authorization: Bearer host-token");
        connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // A client the platform has not declared stays undeclared, whatever the tenants state: the answer is no row, the client has no base address and nothing is sent.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9322")]
    public async Task AClientTheTenantsDeclareAndThePlatformDoesNotIsNotDeclaredAndNothingIsSent()
    {
        await using var server = new Listener();
        var connections = new Mock<IConnectionConfigurationProvider>();
        var reader = connections.As<IPlatformOwnedReader<IConnectionImplementationConfiguration>>();
        reader
            .Setup(c => c.GetPlatformOwned(ClientName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(default!));
        connections
            .Setup(c => c.Get(ClientName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(
                new HttpConnectionConfiguration { Name = ClientName, Domain = "Connection", Implementation = "Http", BaseUrl = $"http://127.0.0.1:{server.Port}/" }));
        using var provider = HostOver(connections.Object, _ => true);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        client.BaseAddress.ShouldBeNull();
        await Should.ThrowAsync<InvalidOperationException>(() => client.GetAsync("ping", TestContext.Current.CancellationToken));
        server.Accepted.ShouldBe(0);
        connections.Verify(c => c.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // The platform's row read fails (two platform tenants state the name, or the store failed): the client has no base address and nothing is sent.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api.FDW9322")]
    public async Task AFailedReadOfThePlatformsRowLeavesTheClientWithNoBaseAddressAndNothingIsSent()
    {
        await using var server = new Listener();
        var connections = new Mock<IConnectionConfigurationProvider>();
        var reader = connections.As<IPlatformOwnedReader<IConnectionImplementationConfiguration>>();
        reader
            .Setup(c => c.GetPlatformOwned(ClientName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("the platform states the name twice")));
        using var provider = HostOver(connections.Object, _ => true);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        client.BaseAddress.ShouldBeNull();
        await Should.ThrowAsync<InvalidOperationException>(() => client.GetAsync("ping", TestContext.Current.CancellationToken));
        server.Accepted.ShouldBe(0);
    }

    private static ServiceProvider HostOver(IConnectionConfigurationProvider connections, Func<Uri, bool> allowed)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(connections);
        builder.Services.AddSingleton<IAccessTokenProvider, Token>();
        builder.Services.AddSingleton<IOutboundAddressPolicy>(new Listing(allowed));
        new SchemaClientType().Configure(builder);
        return builder.Services.BuildServiceProvider();
    }
}
