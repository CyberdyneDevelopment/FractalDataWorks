using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>Names the probe data store types and connection kinds the data store type selection tests use.</summary>
public static class DataStoreTypeSelectionProbes
{
    public const string ProbeStoreName = "ProbeFiles";
    public const string AbsentStoreName = "ProbeAbsent";

    /// <summary>The probe store type's name in other case: a kind that names it is not offered the registered type (names compare ordinally).</summary>
    public const string MiscasedStoreName = "probefiles";
}

[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataStoreTypes), DataStoreTypeSelectionProbes.ProbeStoreName)]
public sealed class ProbeFilesDataStoreType : DataStoreTypeBase<IDataStoreImplementationConfiguration>
{
    public ProbeFilesDataStoreType() : base(DataStoreTypeSelectionProbes.ProbeStoreName, "Probe files", "A data store type only these tests register") { }

    public override IDataStoreBuilder SupplyBuilder(ILogger? logger = null) => throw new NotSupportedException();

    // A probe: it holds the one container type (Endpoint, Fdw.Data.Http) that the tests which use it register.
    public override IReadOnlyList<string> ContainerTypeNames => ["Endpoint"];

    // A probe is a real store type the tests select, never a plan only.
    public override bool IsAbstract => false;
}

[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), "ProbeTransport")]
public sealed class ProbeTransportConnectionType : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    public ProbeTransportConnectionType() : base("ProbeTransport", "ProbeTransport", "Probe transport", "Carries files for these tests", "Test") { }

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
    /// <remarks>This kind calls no address that the platform administrator's list of allowed addresses governs: it opens what its configuration states (a server, a file, a path), not an http or https address.</remarks>
    protected override Fdw.Results.IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([]);

    protected override Fdw.Results.IGenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots> DescribeCredentials(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots>.Success(Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots.None);

    protected override Fdw.Results.IGenericResult<bool> DecideReadsStoredSecret(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<bool>.Success(false);

    protected override Fdw.Results.IGenericResult BindCredentialReferences(
        MockConnectionConfiguration configuration,
        string secretManagerName,
        System.Collections.Generic.IReadOnlyDictionary<string, string> secretKeyByField, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult.Success();

    protected override IReadOnlyList<string> DataStoreTypeNames =>
        [DataStoreTypeSelectionProbes.AbsentStoreName, DataStoreTypeSelectionProbes.ProbeStoreName, DataStoreTypeSelectionProbes.MiscasedStoreName];
}

[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), "ProbeNoStores")]
public sealed class ProbeNoStoresConnectionType : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    public ProbeNoStoresConnectionType() : base("ProbeNoStores", "ProbeNoStores", "Probe no stores", "Backs no data store type", "Test") { }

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
    /// <remarks>This kind calls no address that the platform administrator's list of allowed addresses governs: it opens what its configuration states (a server, a file, a path), not an http or https address.</remarks>
    protected override Fdw.Results.IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([]);

    protected override Fdw.Results.IGenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots> DescribeCredentials(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots>.Success(Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots.None);

    protected override Fdw.Results.IGenericResult<bool> DecideReadsStoredSecret(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult<bool>.Success(false);

    protected override Fdw.Results.IGenericResult BindCredentialReferences(
        MockConnectionConfiguration configuration,
        string secretManagerName,
        System.Collections.Generic.IReadOnlyDictionary<string, string> secretKeyByField, Microsoft.Extensions.Logging.ILogger logger)
        => Fdw.Results.GenericResult.Success();
}

