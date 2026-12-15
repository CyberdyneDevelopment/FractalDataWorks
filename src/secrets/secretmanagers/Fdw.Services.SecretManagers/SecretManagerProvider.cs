using Microsoft.Extensions.Logging;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;

namespace Fdw.Services.SecretManagers;

/// <summary>
/// The SecretManagers domain provider. Behaviourally identical to
/// <see cref="DomainServiceProviderBase{TService, TConfiguration, TFactory, TConfigurationProvider}"/> —
/// it exists so the domain's own <see cref="ISecretManagerProvider"/> interface has a concrete type
/// behind it.
/// </summary>
/// <remarks>
/// Why: consumers that need a secret manager BY NAME (connection factories, most of all) take
/// <see cref="ISecretManagerProvider"/> as a constructor dependency. Without a concrete type that
/// implements it, the only injectable shape is the raw <c>IDomainServiceProvider&lt;,&gt;</c>, which
/// FDW045 forbids in a factory constructor. Mirrors <c>ConnectionProvider</c>, which is the
/// same one-line specialisation for the Connections domain.
/// </remarks>
public sealed class SecretManagerProvider
    : DomainServiceProviderBase<
          ISecretManager,
          ISecretManagerImplementationConfiguration,
          ISecretManagerServiceFactory<ISecretManager, ISecretManagerImplementationConfiguration>,
          ISecretManagerConfigurationProvider>,
      ISecretManagerProvider
{
    /// <summary>Gets how this provider reads the configuration it builds a service from.</summary>
    /// <remarks>This domain has no description fill today, so its configuration is read whole (FDW-7354).</remarks>
    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.Whole;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretManagerProvider"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="slotValues">What fills the slot placeholders a secret manager's declared fields state (FDW-8433); without it such a secret manager is refused.</param>
    public SecretManagerProvider(ILogger<SecretManagerProvider> logger, ISlotValues? slotValues = null)
        : base(logger)
        => SlotValues = slotValues;

    /// <inheritdoc />
    protected override ISlotValues? SlotValues { get; }
}
