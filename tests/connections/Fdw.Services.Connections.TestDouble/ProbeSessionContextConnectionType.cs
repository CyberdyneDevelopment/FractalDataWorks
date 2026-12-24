using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.MsSql;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>
/// A connection kind that applies the SQL Server session contexts, which tell the store who is calling, so what a gateway over it keeps for
/// one person can be shown not to answer another (FDW-10477).
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), OptionName)]
public sealed class ProbeSessionContextConnectionType
    : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    /// <summary>The discriminator this option registers under.</summary>
    public const string OptionName = "ProbeSessionContext";

    /// <summary>Initializes a new instance of the <see cref="ProbeSessionContextConnectionType"/> class.</summary>
    public ProbeSessionContextConnectionType()
        : base(OptionName, OptionName, "Probe session context", "Applies the SQL Server session contexts", "Test")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyCollection<ISessionContext> SessionContextTypes => MsSqlSessionContextTypes.All();

    /// <inheritdoc/>
    protected override Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration> EndpointAuthenticationDeclaration
        => Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration>.None;

    /// <inheritdoc/>
    protected override IGenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> BuildImplementationProvider(
        IMockConnectionFactory factory, Fdw.Services.SecretManagers.Abstractions.ISecretManagerProvider secretManagers, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory)
        => GenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>.Failure(
            Fdw.Services.Connections.Results.ConnectionsResultCodes.ByName("ImplementationProviderNotOffered"),
            ResultDetails.Create("connectionType", Name));

    /// <inheritdoc/>
    protected override IGenericResult<bool> DecideHostIdentity(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    protected override IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([]);

    /// <inheritdoc/>
    protected override IGenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots> DescribeCredentials(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots>.Success(Fdw.Services.Connections.Abstractions.Authentication.ConnectionCredentialSlots.None);

    /// <inheritdoc/>
    protected override IGenericResult<bool> DecideReadsStoredSecret(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    protected override IGenericResult BindCredentialReferences(
        MockConnectionConfiguration configuration,
        string secretManagerName,
        System.Collections.Generic.IReadOnlyDictionary<string, string> secretKeyByField, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult.Success();
}
