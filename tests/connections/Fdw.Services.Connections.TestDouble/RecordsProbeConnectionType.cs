using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>A test connection kind that builds its connections with the registered <see cref="IMockConnectionFactory"/> (FDW-10425).</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), OptionName)]
public sealed class RecordsProbeConnectionType
    : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    /// <summary>The discriminator this option registers under.</summary>
    public const string OptionName = "RecordsProbe";

    /// <summary>Initializes a new instance of the <see cref="RecordsProbeConnectionType"/> class.</summary>
    public RecordsProbeConnectionType()
        : base(
            name: OptionName,
            sectionName: OptionName,
            displayName: "Records probe (test)",
            description: "Test-owned connection built by the registered factory.",
            category: "Test")
    {
    }

    /// <inheritdoc/>
    protected override ConnectionAuthentication<MockConnectionConfiguration> EndpointAuthenticationDeclaration
        => ConnectionAuthentication<MockConnectionConfiguration>.None;

    /// <inheritdoc/>
    protected override Result<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> BuildImplementationProvider(
        IMockConnectionFactory factory, ISecretManagerProvider secretManagers, ILoggerFactory? loggerFactory)
        => Result<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>.Succeeded(new MockConnectionProvider(factory));

    /// <inheritdoc/>
    protected override Result<bool> DecideHostIdentity(MockConnectionConfiguration configuration, ILogger logger)
        => Result<bool>.Succeeded(false);

    /// <inheritdoc/>
    protected override Result<IReadOnlyList<Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, ILogger logger)
        => Result<IReadOnlyList<Uri>>.Succeeded([]);

    /// <inheritdoc/>
    protected override Result<ConnectionCredentialSlots> DescribeCredentials(MockConnectionConfiguration configuration, ILogger logger)
        => Result<ConnectionCredentialSlots>.Succeeded(ConnectionCredentialSlots.None);

    /// <inheritdoc/>
    protected override Result<bool> DecideReadsStoredSecret(MockConnectionConfiguration configuration, ILogger logger)
        => Result<bool>.Succeeded(false);

    /// <inheritdoc/>
    protected override Result BindCredentialReferences(
        MockConnectionConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField, ILogger logger)
        => Result.Succeeded();
}
