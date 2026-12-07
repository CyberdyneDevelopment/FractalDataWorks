using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>A connection type that calls the one address its Root states, which is what the allowed-address check reads from an Http connection (FDW-9244).</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), "ProbeAddressed")]
public sealed class ProbeAddressedConnectionType : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    public ProbeAddressedConnectionType() : base("ProbeAddressed", "ProbeAddressed", "Probe addressed", "Calls the one address its Root states, for the tests of the allowed-address check", "Test") { }

    protected override Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration> EndpointAuthenticationDeclaration
        => Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration>.None;

    protected override Fdw.Results.IGenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<Fdw.Services.Connections.Abstractions.IGenericConnection, Fdw.Services.Connections.Abstractions.IConnectionImplementationConfiguration>> BuildImplementationProvider(
        IMockConnectionFactory factory, Fdw.Services.SecretManagers.Abstractions.ISecretManagerProvider secretManagers, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory)
        => Fdw.Results.GenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<Fdw.Services.Connections.Abstractions.IGenericConnection, Fdw.Services.Connections.Abstractions.IConnectionImplementationConfiguration>>.Failure(
            Fdw.Services.Connections.Results.ConnectionsResultCodes.ByName("ImplementationProviderNotOffered"),
            Fdw.Results.ResultDetails.Create("connectionType", Name));

    protected override Fdw.Results.IGenericResult<bool> DecideHostIdentity(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    /// <remarks>This kind calls the one address its configuration's <c>Root</c> states, as an Http connection calls its BaseUrl.</remarks>
    protected override Fdw.Results.IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([new System.Uri(configuration.Root)]);

    protected override Fdw.Results.IGenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots> DescribeCredentials(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots>.Success(Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots.None);

    protected override Fdw.Results.IGenericResult<bool> DecideReadsStoredSecret(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<bool>.Success(false);

    protected override Fdw.Results.IGenericResult BindCredentialReferences(
        MockConnectionConfiguration configuration,
        string secretManagerName,
        System.Collections.Generic.IReadOnlyDictionary<string, string> secretKeyByField, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult.Success();

    protected override IReadOnlyList<string> DataStoreTypeNames => [];
}
