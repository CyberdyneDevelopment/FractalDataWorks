using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.TestDouble;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// A connection whose authentication method requires a secret that has not been set is refused with a coded, logged message
/// before anything is built, and is built once the secret is set.
/// </summary>
public sealed class ConnectionCredentialRequirementTests
{
    private const string Minted = "MsSqlSecrets|Connection-0123456789abcdef0123456789abcdef-SecretKeyName";

    [Fact]
    public async Task AConnectionWithNoSecretIsRefusedByNameAndOpensOnceTheSecretIsSet()
    {
        var row = Row(string.Empty);
        row.Description = SecretProbeConnectionType.Reference(string.Empty, string.Empty);
        var (provider, implementation, logger) = Provider(row);

        var refused = await provider.Get(row.Name, TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.Code!.Name.ShouldBe("CredentialNotSet");
        refused.FailureReason().Message.ShouldContain("warehouse");
        refused.FailureReason().Message.ShouldContain("SecretKeyName");
        implementation.Invocations.ShouldBeEmpty();
        logger.Invocations.ShouldContain(invocation => invocation.Method.Name == nameof(ILogger.Log) && ((EventId)invocation.Arguments[1]).Id == 120001);

        row.Description = Minted;
        var opened = await provider.Get(row.Name, TestContext.Current.CancellationToken);

        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        implementation.Invocations.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AConnectionThatReadsNoSecretIsBuiltWithoutOne()
    {
        var row = Row(string.Empty);
        row.Implementation = MockConnectionType.OptionName;
        var (provider, implementation, _) = Provider(row);

        var opened = await provider.Get(row, TestContext.Current.CancellationToken);

        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        implementation.Invocations.Count.ShouldBe(1);
    }

    [Fact]
    public void AnOptionalCredentialThatIsNotSetIsNotRequired()
    {
        var slots = ConnectionCredentialSlots.From(
            "PrivateKey", [new ConnectionCredentialField("Passphrase", "Passphrase", secret: true) { Optional = true }],
            new Dictionary<string, string?>(StringComparer.Ordinal));

        slots.MissingFields.ShouldBe(["Passphrase"]);
        slots.MissingRequiredFields.ShouldBeEmpty();
    }

    private static MockConnectionConfiguration Row(string description) => new()
    {
        Id = Guid.NewGuid(),
        Name = "warehouse",
        Domain = "Connection",
        Implementation = SecretProbeConnectionType.OptionName,
        Description = description,
    };

    private static (ConnectionProvider Provider, Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> Implementation, Mock<ILogger<ConnectionProvider>> Logger) Provider(
        MockConnectionConfiguration row)
    {
        var store = new Mock<IDomainConfigurationProvider<IConnectionImplementationConfiguration>>();
        store.Setup(s => s.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(row));

        var implementation = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();
        implementation.Setup(i => i.Create(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IGenericConnection>.Success(Mock.Of<IGenericConnection>()));

        var logger = new Mock<ILogger<ConnectionProvider>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var provider = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), logger.Object);
        provider.Register(store.Object).IsSuccess.ShouldBeTrue();
        provider.Register(row.Implementation, () => implementation.Object).IsSuccess.ShouldBeTrue();
        return (provider, implementation, logger);
    }
}
