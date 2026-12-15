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
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Outbound;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Clients.Configuration;
using Fdw.Services.Pipelines.Clients.Validation;
using Fdw.Web.Clients.Abstractions.Registration;
using Fdw.Web.Http.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Pipelines.Clients.Tests;

/// <summary>
/// The pipeline job client provider gives a job client over any named HTTP connection, read from configuration, and over the connection this
/// host's PipelineJobDispatch row names. A connection the platform does not hold, or one that is not an Http connection, is a failed result.
/// </summary>
public sealed class PipelineJobClientProviderTests
{
    private const string JobsConnection = "EtlJobs";
    private const string StoreConnection = "Warehouse";

    private sealed class Token : IAccessTokenProvider
    {
        public Task<string?> GetAccessToken(CancellationToken cancellationToken = default) => Task.FromResult<string?>("host-token");
    }

    private sealed class AllowEverything : IOutboundAddressPolicy
    {
        public Task<IGenericResult> Check(Uri address, CancellationToken cancellationToken = default) => Task.FromResult(GenericResult.Success());

        public IGenericResult CheckBound(Uri connectionAddress, Uri requested) => GenericResult.Success();
    }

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

        public ConcurrentQueue<string> Requests { get; } = new();

        private async Task Accept()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var peer = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    var stream = peer.GetStream();
                    var buffer = new byte[8192];
                    var read = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                    Requests.Enqueue(Encoding.ASCII.GetString(buffer, 0, read));
                    await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"u8.ToArray(), _stop.Token).ConfigureAwait(false);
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

    private static Mock<IConnectionConfigurationProvider> Connections(int port)
    {
        var connections = new Mock<IConnectionConfigurationProvider>();
        var platform = connections.As<IPlatformOwnedReader<IConnectionImplementationConfiguration>>();
        // As the real provider answers a name no platform connection holds: a read that succeeded with no value.
        platform.Setup(reader => reader.GetPlatformOwned(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(default!));
        platform.Setup(reader => reader.GetPlatformOwned(JobsConnection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(new HttpConnectionConfiguration
            {
                Name = JobsConnection,
                Domain = "Connection",
                Implementation = "Http",
                BaseUrl = $"http://127.0.0.1:{port}/api/v1/",
            }));

        var store = new Mock<IConnectionImplementationConfiguration>();
        store.SetupGet(connection => connection.Implementation).Returns("MsSql");
        platform.Setup(reader => reader.GetPlatformOwned(StoreConnection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(store.Object));
        return connections;
    }

    private static Mock<IPipelineJobDispatchConfigurationProvider> Dispatch(string defaultConnectionName)
    {
        var dispatch = new Mock<IPipelineJobDispatchConfigurationProvider>();
        dispatch.Setup(provider => provider.GetCurrent(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineJobDispatchImplementationConfiguration>.Success(new PipelineJobDispatchConfiguration
            {
                Name = "Default",
                Domain = "PipelineJobDispatch",
                Implementation = "PipelineJobDispatch",
                DefaultConnectionName = defaultConnectionName,
            }));
        return dispatch;
    }

    private static ServiceProvider Host(int port, Mock<IPipelineJobDispatchConfigurationProvider> dispatch)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(Connections(port).Object);
        builder.Services.AddSingleton<IAccessTokenProvider, Token>();
        builder.Services.AddSingleton<IOutboundAddressPolicy, AllowEverything>();
        builder.Services.AddSingleton(dispatch.Object);

        var type = new PipelineJobClientType();
        type.Configure(builder).IsSuccess.ShouldBeTrue();
        type.Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        return builder.Services.BuildServiceProvider();
    }

    private static TriggerPipelineRequest Request() => new() { Id = Guid.CreateVersion7(), TriggerSource = "Scheduled" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AClientOverAKnownHttpConnectionSendsToItsAddressWithTheHostToken()
    {
        await using var server = new Listener();
        using var provider = Host(server.Port, Dispatch(JobsConnection));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().Get(JobsConnection, TestContext.Current.CancellationToken);
        client.IsSuccess.ShouldBeTrue();
        await client.Value!.Trigger(Request(), TestContext.Current.CancellationToken);

        server.Requests.TryDequeue(out var sent).ShouldBeTrue();
        sent.ShouldStartWith("POST /api/v1/etl/trigger/pipeline");
        sent.ShouldContain("Authorization: Bearer host-token");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AConnectionThePlatformDoesNotHoldIsAFailureThatNamesIt()
    {
        using var provider = Host(1, Dispatch(JobsConnection));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().Get("Nowhere", TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.CurrentMessage.ShouldNotBeNull().ShouldContain("Nowhere");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AConnectionThatIsNotAnHttpConnectionIsAFailureThatSaysSo()
    {
        using var provider = Host(1, Dispatch(JobsConnection));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().Get(StoreConnection, TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.CurrentMessage.ShouldNotBeNull().ShouldContain("not an Http connection");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AConnectionWithNoNameIsAFailure()
    {
        using var provider = Host(1, Dispatch(JobsConnection));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().Get(" ", TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheJobClientAHostIsGivenByTypeSendsOverTheConnectionItsDispatchRowNames()
    {
        await using var server = new Listener();
        using var provider = Host(server.Port, Dispatch(JobsConnection));
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IPipelineJobClient>().Trigger(Request(), TestContext.Current.CancellationToken);

        server.Requests.TryDequeue(out var sent).ShouldBeTrue();
        sent.ShouldStartWith("POST /api/v1/etl/trigger/pipeline");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheDefaultHttpClientSendsToTheDispatchRowsConnectionWithTheHostToken()
    {
        await using var server = new Listener();
        using var provider = Host(server.Port, Dispatch(JobsConnection));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().GetDefaultHttpClient(TestContext.Current.CancellationToken);
        client.IsSuccess.ShouldBeTrue();
        using var answer = await client.Value!.GetAsync("etl/executions", TestContext.Current.CancellationToken);

        server.Requests.TryDequeue(out var sent).ShouldBeTrue();
        sent.ShouldStartWith("GET /api/v1/etl/executions");
        sent.ShouldContain("Authorization: Bearer host-token");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ADispatchRowThatNamesAConnectionThePlatformDoesNotHoldIsAFailure()
    {
        using var provider = Host(1, Dispatch("Nowhere"));

        var client = await provider.GetRequiredService<IPipelineJobClientProvider>().GetDefault(TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.CurrentMessage.ShouldNotBeNull().ShouldContain("Nowhere");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AHostWithNoDispatchRowHasNoDefaultConnectionAndSaysSo()
    {
        using var provider = Host(1, Dispatch(JobsConnection));
        var clients = new PipelineJobClientProvider(provider, provider.GetRequiredService<IHttpClientFactory>(), null);

        var client = await clients.GetDefault(TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.CurrentMessage.ShouldNotBeNull().ShouldContain("no default connection");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AnUnreadableDispatchRowIsAFailureAndNothingIsSent()
    {
        await using var server = new Listener();
        var dispatch = new Mock<IPipelineJobDispatchConfigurationProvider>();
        dispatch.Setup(provider => provider.GetCurrent(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineJobDispatchImplementationConfiguration>.Failure(new GenericMessage("the PipelineJobDispatch domain holds 0 current rows")));
        using var provider = Host(server.Port, dispatch);
        using var scope = provider.CreateScope();

        var triggered = await scope.ServiceProvider.GetRequiredService<IPipelineJobClient>().Trigger(Request(), TestContext.Current.CancellationToken);

        triggered.IsFailure.ShouldBeTrue();
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AClientOverAConnectionChosenAtRuntimeCarriesTheHandlersOfAClientRegisteredAtStart()
    {
        using var provider = Host(1, Dispatch(JobsConnection));
        var services = new ServiceCollection();
        services.AddApiHttpClient("RegisteredAtStart");
        using var registered = services.BuildServiceProvider();

        var runtime = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(PipelineJobHttpClientOptions.ClientName(JobsConnection));
        var atStart = registered.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get("RegisteredAtStart");

        runtime.HttpClientActions.Count.ShouldBe(atStart.HttpClientActions.Count);
        runtime.HttpMessageHandlerBuilderActions.Count.ShouldBe(atStart.HttpMessageHandlerBuilderActions.Count);
        runtime.HttpMessageHandlerBuilderActions.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void ADispatchRowMustNameItsDefaultConnection()
    {
        var validator = new PipelineJobDispatchConfigurationValidator();

        validator.Validate(new PipelineJobDispatchConfiguration
        {
            Name = "Default",
            Domain = "PipelineJobDispatch",
            Implementation = "PipelineJobDispatch",
        }).IsValid.ShouldBeFalse();

        validator.Validate(new PipelineJobDispatchConfiguration
        {
            Name = "Default",
            Domain = "PipelineJobDispatch",
            Implementation = "PipelineJobDispatch",
            DefaultConnectionName = JobsConnection,
        }).IsValid.ShouldBeTrue();
    }
}
