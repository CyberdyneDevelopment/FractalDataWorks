using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>
/// The <c>MockConnection</c> <c>[Implementation]</c> this assembly supplies to
/// <see cref="ConnectionTypes"/>.
/// </summary>
/// <remarks>
/// <para>
/// Why an option rather than a bare configuration class: a schema declaring
/// <c>"Implementation": "MockConnection"</c> is resolved by
/// <c>ConnectionTypes.ByName</c>, and a configuration type alone registers nothing. The
/// configuration used to carry only <c>[ManagedConfiguration]</c> and live in the test assembly, where
/// no module initializer could ever reach it — the generator scans referenced assemblies, never the
/// compilation it runs in — so the lookup failed on every run and the schema-load test could not pass.
/// </para>
/// <para>
/// Why a mock rather than a real connection: the tests assert that the loader resolves a connection's
/// typed body from its discriminator. Which connection it is does not matter, only that one is
/// registered and its body comes back strongly typed. Every real connection implementation lives in
/// reference-servicetypes, so reaching for one would give an FDW test a dependency on a downstream
/// repo purely to obtain a shape it never inspects.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[Implementation(typeof(ConnectionTypes), OptionName)]
public sealed class MockConnectionType
    : ConnectionTypeBase<IGenericConnection, IMockConnectionFactory, MockConnectionConfiguration>
{
    /// <summary>The discriminator this option registers under.</summary>
    public const string OptionName = "MockConnection";

    /// <summary>Initializes a new instance of the <see cref="MockConnectionType"/> class.</summary>
    public MockConnectionType()
        : base(
            name: OptionName,
            sectionName: OptionName,
            displayName: "Mock (test)",
            description: "Test-owned connection whose typed body the schema-load tests resolve.",
            category: "Test")
    {
    }

    /// <inheritdoc/>
    protected override Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration> EndpointAuthenticationDeclaration
        => Fdw.Services.Connections.Abstractions.Authentication.ConnectionAuthentication<MockConnectionConfiguration>.None;

    /// <inheritdoc/>
    /// <remarks>A test double reaches nothing, so it builds no provider.</remarks>

    protected override Fdw.Results.IGenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<Fdw.Services.Connections.Abstractions.IGenericConnection, Fdw.Services.Connections.Abstractions.IConnectionImplementationConfiguration>> BuildImplementationProvider(
        IMockConnectionFactory factory, Fdw.Services.SecretManagers.Abstractions.ISecretManagerProvider secretManagers, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory)
        => Fdw.Results.GenericResult<Fdw.Services.Abstractions.IImplementationServiceProvider<Fdw.Services.Connections.Abstractions.IGenericConnection, Fdw.Services.Connections.Abstractions.IConnectionImplementationConfiguration>>.Failure(
            Fdw.Services.Connections.Results.ConnectionsResultCodes.ByName("ImplementationProviderNotOffered"),
            Fdw.Results.ResultDetails.Create("connectionType", Name));

    /// <inheritdoc/>
    /// <remarks>A test double reaches nothing, so it presents no identity at all.</remarks>
    protected override IGenericResult<bool> DecideHostIdentity(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<bool>.Success(false);

    /// <inheritdoc/>
    /// <remarks>This kind calls no address that the platform administrator's list of allowed addresses governs: it opens what its configuration states (a server, a file, a path), not an http or https address.</remarks>
    protected override IGenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>> DecideAddressesCalled(MockConnectionConfiguration configuration, Microsoft.Extensions.Logging.ILogger logger)
        => GenericResult<System.Collections.Generic.IReadOnlyList<System.Uri>>.Success([]);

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
