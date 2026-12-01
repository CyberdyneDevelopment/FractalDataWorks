using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis.Abstractions;
using Fdw.Aegis.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Data.Configuration;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.TestDouble;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Aegis.McpServer.Tests;

/// <summary>
/// Shared xUnit class fixture: builds two synthetic downstream stubs (one polite, one hostile) + the
/// REAL Aegis DI graph exactly ONCE for the whole <see cref="AegisNonExposureTests"/> class.
/// </summary>
/// <remarks>
/// Why shared, not per-Fact: <c>SecretManagerTypes</c>' generated <c>Register(...)</c> guards each
/// option's <c>Register</c> with a process-static <c>_registeredOptionNames</c> set —
/// by design, a real host calls <c>Register(...)</c> exactly once per process. Building a fresh
/// <see cref="IServiceCollection"/> per test and calling <c>Register(...)</c> against it repeatedly
/// would silently skip registration on every host after the first, so the fixture mirrors the real
/// one-host-per-process shape and each <see cref="Xunit.Fact"/> only creates a fresh DI *scope* off
/// this one host, matching how <c>ModelContextProtocol</c>'s <c>WithTools&lt;T&gt;</c> activates a
/// tool per call in production. Every adversarial case (hostile downstream, header-invalid secret) is
/// therefore expressed as an extra declared connection/command/secret on this one host, not a second
/// host.
/// <para>
/// The declared commands are the AegisCommand domain, read through
/// <see cref="IAegisCommandConfigurationProvider"/>; the fixture registers one that answers from
/// memory before the host registers its own, which TryAdd then leaves in place.
/// </para>
/// <para>
/// The secret managers are the SecretManager domain, read through
/// <see cref="ISecretManagerConfigurationProvider"/>; the fixture registers one that answers from memory
/// AFTER the host's own registration (the domain registers its provider with <c>AddSingleton</c>, so the last
/// registration is the one resolved). It declares <c>EnvSecrets</c> as the test-owned <c>Synthetic</c> secret
/// manager, which reads environment variables under <c>FDW_SECRET_</c>. This is a test double for a
/// configuration SOURCE only: the injector, the policy evaluator, the HTTP target and the tool service are the
/// real ones. The production Aegis host reads its rows through the configuration gateway over a declared
/// connection (FDW-1119); this fixture runs no gateway, so it cannot use the domain's own providers.
/// </para>
/// </remarks>
public sealed class AegisTestFixture : IAsyncLifetime
{
    private const string TokenEnvironmentVariable = "FDW_SECRET_AEGIS_SYNTHETIC_TOKEN";
    private const string BadCharTokenEnvironmentVariable = "FDW_SECRET_AEGIS_BADCHAR_TOKEN";

    /// <summary>Gets the polite synthetic downstream stub (returns only a fingerprint).</summary>
    public SyntheticEchoStub Stub { get; private set; } = null!;

    /// <summary>Gets the hostile downstream stub (echoes the received credential in its body).</summary>
    public SyntheticEchoStub HostileStub { get; private set; } = null!;

    /// <summary>Gets the log line collector attached to the host's logging pipeline.</summary>
    public ListLoggerProvider LogCollector { get; private set; } = null!;

    /// <summary>Gets the built host — one per fixture instance, per process.</summary>
    public IHost Host { get; private set; } = null!;

    /// <summary>Gets the random per-run token backing <c>FDW_SECRET_AEGIS_SYNTHETIC_TOKEN</c>.</summary>
    public string Token { get; private set; } = null!;

    /// <summary>
    /// Gets a random per-run secret that is INVALID as an HTTP header value (contains a newline),
    /// backing <c>FDW_SECRET_AEGIS_BADCHAR_TOKEN</c> — used to prove the injector rejects it before
    /// building a header and never surfaces it.
    /// </summary>
    public string BadCharToken { get; private set; } = null!;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        Stub = await SyntheticEchoStub.Start(hostile: false).ConfigureAwait(false);
        HostileStub = await SyntheticEchoStub.Start(hostile: true).ConfigureAwait(false);

        Token = Guid.NewGuid().ToString("N");
        BadCharToken = $"bad\n{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(TokenEnvironmentVariable, Token);
        Environment.SetEnvironmentVariable(BadCharTokenEnvironmentVariable, BadCharToken);

        LogCollector = new ListLoggerProvider();

        var schema = BuildSchema(Stub.Address, HostileStub.Address);

        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(LogCollector);
        builder.Logging.SetMinimumLevel(LogLevel.Trace);

        builder.Services.AddSingleton(CommandProvider());

        AegisHostRegistration.Configure(builder, loggerFactory: null);
        AegisHostRegistration.Register(builder, schema, loggerFactory: null);
        builder.Services.AddSingleton(SecretManagerSource());
        // Why registered and strict: SecretManagerTypes requires the descriptions writer at Initialize (SECRETMGR-60391); a real host gets it from the Descriptions service type, which
        // AegisHostRegistration.RegisterConfigurationSource registers. This fixture builds its own configuration source and never saves a secret manager, so a call to the writer is a defect (FDW-6208).
        builder.Services.AddSingleton<Fdw.Services.Descriptions.IDescriptionWriter>(new Moq.Mock<Fdw.Services.Descriptions.IDescriptionWriter>(Moq.MockBehavior.Strict).Object);

        Host = builder.Build();

        AegisHostRegistration.Initialize(Host, loggerFactory: null);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable(TokenEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(BadCharTokenEnvironmentVariable, null);
        await Host.StopAsync().ConfigureAwait(false);
        Host.Dispose();
        await Stub.DisposeAsync().ConfigureAwait(false);
        await HostileStub.DisposeAsync().ConfigureAwait(false);
    }

    private static ConfigurationSchema BuildSchema(string stubAddress, string hostileAddress) => new()
    {
        Connections =
        [
            new HttpConnectionConfiguration { Name = "synthetic-echo", Implementation = "Http", BaseUrl = stubAddress },
            new HttpConnectionConfiguration { Name = "hostile-echo", Implementation = "Http", BaseUrl = hostileAddress },
        ],
    };

    private static IAegisCommandConfigurationProvider CommandProvider()
    {
        IReadOnlyList<IApprovalPolicyConfiguration> commands =
        [
            PreApproved("echo_credential", "synthetic-echo", "AEGIS_SYNTHETIC_TOKEN"),
            new AdHocCommandConfiguration
            {
                Name = "echo_adhoc",
                Domain = "AegisCommand",
                Implementation = "AdHoc",
                ConnectionName = "synthetic-echo",
                SecretManagerName = "EnvSecrets",
                SecretKeyName = "AEGIS_SYNTHETIC_TOKEN",
            },
            PreApproved("echo_hostile", "hostile-echo", "AEGIS_SYNTHETIC_TOKEN"),
            PreApproved("echo_badchar", "synthetic-echo", "AEGIS_BADCHAR_TOKEN"),
        ];

        var provider = new Mock<IAegisCommandConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IApprovalPolicyConfiguration>>.Success(commands));
        // The host builds the domain providers it declares at start and asks each whether its attaches were accepted (FDW-8314), so the stand-in
        // is a domain provider too and answers that they were.
        provider.As<IDomainConfigurationProvider>().Setup(p => p.AttachedImplementations()).Returns(GenericResult.Success());
        return provider.Object;
    }

    private static ISecretManagerConfigurationProvider SecretManagerSource()
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => name == "EnvSecrets"
                ? GenericResult<ISecretManagerImplementationConfiguration>.Success(new SyntheticSecretManagerConfiguration
                {
                    Name = "EnvSecrets",
                    Domain = "SecretManager",
                    Implementation = SyntheticSecretManagerType.OptionName,
                    Prefix = "FDW_SECRET_",
                })
                : throw new InvalidOperationException($"The fixture declares no secret manager named '{name}'."));
        // The host builds the domain providers it declares at start and asks each whether its attaches were accepted (FDW-8314), so the stand-in
        // is a domain provider too and answers that they were.
        provider.As<IDomainConfigurationProvider>().Setup(p => p.AttachedImplementations()).Returns(GenericResult.Success());
        return provider.Object;
    }

    private static PreApprovedCommandConfiguration PreApproved(string name, string connectionName, string secretKeyName) => new()
    {
        Name = name,
        Domain = "AegisCommand",
        Implementation = "PreApproved",
        ConnectionName = connectionName,
        SecretManagerName = "EnvSecrets",
        SecretKeyName = secretKeyName,
        ParameterAllowList =
        [
            new ParameterAllowEntryConfiguration
            {
                ParameterName = "mode",
                Required = true,
                PermittedValues = [new PermittedValueConfiguration { Value = "echo" }],
            },
        ],
    };
}
