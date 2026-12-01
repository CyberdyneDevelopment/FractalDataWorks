using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>A connection kind that can look one table up (FDW-7988; here because the registration generator only scans referenced assemblies) and answers what a test states, counting each call.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), OptionName)]
public sealed class LookupProbeConnectionType
    : ConnectionTypeBase<IGenericConnection, ILookupProbeConnectionFactory, LookupProbeConnectionConfiguration>, ISingleContainerDiscovery
{
    /// <summary>The discriminator this option registers under.</summary>
    public const string OptionName = "LookupProbe";

    /// <summary>Initializes a new instance of the <see cref="LookupProbeConnectionType"/> class.</summary>
    public LookupProbeConnectionType() : base(OptionName, OptionName, "Lookup probe", "A connection kind that looks one table up and answers what a test states", "Test") { }

    /// <summary>Gets the number of lookups since <see cref="Reset"/>.</summary>
    public int Calls { get; private set; }

    /// <summary>Gets or sets what the next lookup answers; a test states it, none is assumed.</summary>
    public Func<string, string, IGenericResult<IStorageContainer?>>? Answer { get; set; }

    /// <inheritdoc/>
    public override IReadOnlyList<ISchemaDiscoveryType> SupportedDiscoveryTypes =>
        [SchemaDiscoveryTypes.ByName(LookupProbeSchemaDiscovery.OptionName), SchemaDiscoveryTypes.None];

    /// <summary>Forgets what was recorded and the answer.</summary>
    public void Reset()
    {
        Calls = 0;
        Answer = null;
    }

    /// <inheritdoc/>
    public Task<IGenericResult<IStorageContainer?>> DiscoverContainer(
        IGenericConnection connection, ISchemaDiscoveryType discoveryType, string pathValue, string containerName, CancellationToken cancellationToken)
    {
        Calls++;
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Answer is { } answer ? answer(pathValue, containerName) : throw new InvalidOperationException("A test states the probe's answer before it calls."));
    }

    /// <inheritdoc/>
    protected override Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<LookupProbeConnectionConfiguration> EndpointAuthenticationDeclaration
        => Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<LookupProbeConnectionConfiguration>.None;

    /// <inheritdoc/>
    protected override IGenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> BuildImplementationProvider(
        ILookupProbeConnectionFactory factory, Fdw.Services.SecretManagers.Abstractions.ISecretManagerProvider secretManagers, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory)
        => GenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>.Failure(
            Fdw.Services.Connections.Results.ConnectionsResultCodes.ByName("ImplementationProviderNotOffered"),
            ResultDetails.Create("connectionType", Name));

    /// <inheritdoc/>
    protected override IGenericResult<bool> DecideHostIdentity(LookupProbeConnectionConfiguration configuration) => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    protected override IGenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots> DescribeCredentials(LookupProbeConnectionConfiguration configuration)
        => GenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots>.Success(
            Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots.None);

    /// <inheritdoc/>
    protected override IGenericResult<bool> DecideReadsStoredSecret(LookupProbeConnectionConfiguration configuration) => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    protected override IGenericResult BindCredentialReferences(
        LookupProbeConnectionConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField)
        => GenericResult.Success();
}
