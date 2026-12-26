using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Logging;
using Fdw.Services.Results;
using Fdw.ServiceTypes;
using Fdw.Conventions;

namespace Fdw.Services;

/// <summary>
/// The one implementation of the platform provider contract. A domain derives a named, closed
/// subclass from it — <c>ConnectionProvider</c>, <c>NotificationProvider</c> — and nothing closes
/// this type at a use site.
/// </summary>
/// <typeparam name="TService">The service this provider resolves.</typeparam>
/// <typeparam name="TConfiguration">The configuration that service binds to.</typeparam>
/// <typeparam name="TFactory">The factory that builds the service.</typeparam>
/// <typeparam name="TConfigurationProvider">The provider that supplies the typed configuration.</typeparam>
public abstract class DomainServiceProviderBase<TService, TConfiguration, TFactory, TConfigurationProvider>
    : IDomainServiceProvider<TService, TConfiguration, TFactory, TConfigurationProvider>
    where TService : IGenericService
    where TConfiguration : class, IImplementationConfiguration
    where TFactory : IServiceFactory<TService>
    where TConfigurationProvider : IDomainConfigurationProvider<TConfiguration>
{
    private readonly ILogger<DomainServiceProviderBase<TService, TConfiguration, TFactory, TConfigurationProvider>> _logger;
    private readonly Dictionary<string, Func<IImplementationServiceProvider<TService, TConfiguration>>> _implementations
        = new(StringComparer.OrdinalIgnoreCase);
    private IDomainConfigurationProvider<TConfiguration>? _domainConfigurationProvider;

    /// <summary>Gets the registered implementation-provider factories keyed by implementation.</summary>
    protected IDictionary<string, Func<IImplementationServiceProvider<TService, TConfiguration>>> Implementations => _implementations;

    /// <summary>Gets the domain's parent configuration provider.</summary>
    protected IDomainConfigurationProvider<TConfiguration>? DomainConfigurationProvider => _domainConfigurationProvider;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="DomainServiceProviderBase{TService, TConfiguration, TFactory, TConfigurationProvider}"/> class.
    /// </summary>
    /// <param name="logger">The logger for this provider.</param>
    /// <remarks>
    /// No container here, and nothing drained at construction. An implementation provider reaches
    /// this registry because a three-phase Register body handed it over, which is where every DI
    /// registration in this framework already happens; this type only keeps what it was given.
    /// </remarks>
    protected DomainServiceProviderBase(
        ILogger<DomainServiceProviderBase<TService, TConfiguration, TFactory, TConfigurationProvider>> logger)
        => _logger = logger;

    // ── Registration ────────────────────────────────────────────────────────

    /// <inheritdoc />
    public IGenericResult Register(
        string implementation,
        Func<IImplementationServiceProvider<TService, TConfiguration>> implementationProviderFactory)
    {
        _implementations[implementation] = implementationProviderFactory;
        ServiceLogger.ProviderFactoryRegistered(_logger, implementation);
        return GenericResult.Success();
    }
    /// <inheritdoc />
    public IGenericResult Register(IDomainConfigurationProvider<TConfiguration> domainConfigurationProvider)
    {
        _domainConfigurationProvider = domainConfigurationProvider;
        ServiceLogger.DomainConfigurationProviderRegistered(_logger);
        return GenericResult.Success();
    }


    // ── Resolution ──────────────────────────────────────────────────────────

    /// <summary>Gets how this provider reads the configuration it builds a service from (FDW-7351).</summary>
    /// <remarks>
    /// Every provider states it, so one cannot be written without deciding. A provider whose service never shows the configuration's description and never saves the
    /// configuration back states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>, and the read then costs no description query and needs no description language.
    /// A provider whose domain has no description fill states <see cref="ConfigurationReadOptions.Whole"/>, which reads as every read did before the option existed.
    /// </remarks>
    protected abstract ConfigurationReadOptions ReadOptions { get; }

    /// <summary>
    /// Gets what fills the <c>${name}</c> placeholders of a configuration that declares fields for them (<see cref="ISlotPlaceholderConfiguration"/>, FDW-8433), or
    /// <see langword="null"/> in a domain that fills none.
    /// </summary>
    /// <remarks>
    /// A domain whose configurations declare such fields (connections, secret managers, identities) returns the host's <see cref="ISlotValues"/>. A configuration
    /// that states a placeholder in a declared field, in a domain that returns none, is refused (<c>SlotValuesUnavailable</c>), never built with the text as it is.
    /// </remarks>
    protected virtual ISlotValues? SlotValues => null;

    /// <inheritdoc />
    public virtual Task<IGenericResult<TService>> Get(string name, CancellationToken cancellationToken = default)
        => Resolve(name, Admit, cancellationToken);

    /// <inheritdoc />
    public virtual Task<IGenericResult<TService>> Get(Guid id, CancellationToken cancellationToken = default)
        => Resolve(id, Admit, cancellationToken);

    /// <summary>Gets a member by name, admitted by <paramref name="admit"/> in place of <see cref="Admit"/>.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="admit">Admits or refuses the member before it is built.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member built, or the refusal.</returns>
    protected Task<IGenericResult<TService>> Resolve(
        string name, Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit, CancellationToken cancellationToken = default)
        => Build(
            name,
            ct => ReadOptions.FillsMembers
                ? _domainConfigurationProvider!.Get(name, ct)
                : _domainConfigurationProvider!.Get(name, ConfigurationLevels.WholeAggregate, ReadOptions, ct),
            admit,
            cancellationToken);

    /// <summary>Gets a member by id, admitted by <paramref name="admit"/> in place of <see cref="Admit"/>.</summary>
    /// <param name="id">The member's id.</param>
    /// <param name="admit">Admits or refuses the member before it is built.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member built, or the refusal.</returns>
    protected Task<IGenericResult<TService>> Resolve(
        Guid id, Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit, CancellationToken cancellationToken = default)
        => Build(
            id.ToString(),
            ct => ReadOptions.FillsMembers
                ? _domainConfigurationProvider!.Get(id, ct)
                : _domainConfigurationProvider!.Get(id, ConfigurationLevels.WholeAggregate, ReadOptions, ct),
            admit,
            cancellationToken);

    // One read. The configuration comes back carrying the domain it belongs to, so the factory is
    // chosen from the thing already in hand rather than by reading the domain row a second time.
    private async Task<IGenericResult<TService>> Build(
        string identifier,
        Func<CancellationToken, Task<IGenericResult<TConfiguration>>> get,
        Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit,
        CancellationToken cancellationToken)
    {
        ServiceLogger.GettingServiceByName(_logger, identifier);

        if (_domainConfigurationProvider is null)
        {
            return GenericResult<TService>.Failure(
                ServicesResultCodes.ByName("NoDomainConfigurationProvider"),
                _logger,
                ResultDetails.Create("Identifier", identifier));
        }

        var configuration = await get(cancellationToken).ConfigureAwait(false);

        // A read that failed says why (an ambiguous name, an unreachable store, a refused read), and
        // that reason is the answer. Only a read that succeeded and found nothing is a not-found.
        if (!configuration.IsSuccess)
        {
            ServiceLogger.ConfigurationReadFailed(_logger, identifier);
            return configuration.ToNewResult<TService>();
        }

        if (configuration.Value is null)
        {
            return GenericResult<TService>.Failure(
                ServicesResultCodes.ByName("ConfigurationNotFound"),
                _logger,
                ResultDetails.Create("Identifier", identifier));
        }

        return await Create(configuration.Value, identifier, admit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a member may be built at all: asked once for every member, before a factory is chosen and before
    /// anything the factory would fetch (FDW-3951).
    /// </summary>
    /// <param name="configuration">The member's configuration, already read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success to build the member. A failure is the answer for the member: by name, id or configuration the caller
    /// receives it, and the list of every member leaves the member out and logs why.
    /// </returns>
    /// <remarks>
    /// This base admits every member. A domain overrides it where a member can be refused by a fact about the member
    /// rather than by its implementation: the connection domain refuses a disabled connection here.
    /// </remarks>
    protected virtual Task<IGenericResult> Admit(TConfiguration configuration, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult.Success());

    // The member is admitted or the caller gets the refusal; then it is built.
    private async Task<IGenericResult<TService>> Create(
        TConfiguration configuration,
        string identifier,
        Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit,
        CancellationToken cancellationToken)
    {
        var admitted = await admit(configuration, cancellationToken).ConfigureAwait(false);
        return admitted.IsSuccess
            ? await Construct(configuration, identifier, cancellationToken).ConfigureAwait(false)
            : admitted.ToNewResult<TService>();
    }

    // The configuration is already in hand — whether it was just read or handed in by a caller — so
    // this picks the factory the row names and builds. No second read.
    private async Task<IGenericResult<TService>> Construct(
        TConfiguration configuration,
        string identifier,
        CancellationToken cancellationToken)
    {
        if (!_implementations.TryGetValue(configuration.Implementation, out var implementationProviderFactory))
        {
            ServiceLogger.FactoryLookupMiss(
                _logger, GetType().Name, configuration.Implementation, identifier,
                _implementations.Count == 0 ? "<empty>" : string.Join(", ", _implementations.Keys));
            return GenericResult<TService>.Failure(
                ServicesResultCodes.ByName("NoFactoryRegistered"),
                _logger,
                ResultDetails.Create("Implementation", configuration.Implementation, "Identifier", identifier));
        }

        ServiceLogger.FactoryLookupSucceeded(_logger, configuration.Implementation);

        // Invoked here, not stored: the implementation provider is resolved fresh on every call, so
        // whatever lifetime it is actually registered with — Scoped, Transient, Singleton — is honoured
        // every time, instead of freezing whatever the first resolution happened to return.
        var implementationProvider = implementationProviderFactory();

        // The configuration the implementation is handed: the one read, or a copy with the slot placeholders of its declared fields filled (FDW-8433).
        var prepared = SlotPlaceholderFilling.FillOnACopy(configuration, SlotValues, identifier, GetType().Name, _logger);
        if (prepared.IsFailure || prepared.Value is not { } usable)
            return prepared.ToNewResult<TService>();

        // The implementation the row names resolves whatever it needs and builds. This provider does
        // not know what that is, and must not: knowing would mean knowing the implementation.
        var created = await implementationProvider
            .Create(usable, cancellationToken).ConfigureAwait(false);

        // An implementation provider that answers with nothing at all has not built anything, and
        // handing that back would surface as a null reference in the caller instead of a failure.
        return created ?? GenericResult<TService>.Failure(
            ServicesResultCodes.ByName("InvalidFactoryType"),
            _logger,
            ResultDetails.Create("Implementation", configuration.Implementation,
                                 "Identifier", identifier,
                                 "Provider", implementationProvider.GetType().Name));
    }

    // ── Typed views ─────────────────────────────────────────────────────────

    async Task<IGenericResult<T>> IDomainServiceProvider.Get<T>(string name, CancellationToken cancellationToken)
        => Cast<T>(await Get(name, cancellationToken).ConfigureAwait(false), _logger);

    async Task<IGenericResult<T>> IDomainServiceProvider.Get<T>(Guid id, CancellationToken cancellationToken)
        => Cast<T>(await Get(id, cancellationToken).ConfigureAwait(false), _logger);

    async Task<IGenericResult<IReadOnlyList<T>>> IDomainServiceProvider.Get<T>(CancellationToken cancellationToken)
    {
        var result = await Get(cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value is null) return result.ToNewResult<IReadOnlyList<T>>();
        return GenericResult<IReadOnlyList<T>>.Success(result.Value.OfType<T>().ToList());
    }

    /// <summary>Narrows a resolved service to a more specific type.</summary>
    /// <typeparam name="T">The type to narrow to.</typeparam>
    /// <param name="result">The resolved service.</param>
    /// <param name="logger">The logger a failed narrowing writes its line to.</param>
    /// <returns>The narrowed service, or the original failure.</returns>
    protected static IGenericResult<T> Cast<T>(IGenericResult<TService> result, ILogger logger)
        where T : IGenericService
    {
        if (result.IsSuccess)
        {
            return result.Value is T typed
                ? GenericResult<T>.Success(typed)
                : GenericResult<T>.Failure(
                    ServicesResultCodes.ByName("ServiceCastFailed"),
                    logger,
                    ResultDetails.Create("ExpectedType", typeof(T).Name,
                                         "ActualType", result.Value?.GetType().Name ?? LogPlaceholders.Null));
        }

        return result.ToNewResult<T>();
    }

    /// <inheritdoc />
    /// <remarks>
    /// Every member the domain configuration provider holds is built through the same path as a
    /// single <c>Get</c>. The list is all or nothing: a member that fails to build fails the list with
    /// its own failure, because a list that silently leaves members out answers "not stored" for
    /// members that are.
    /// </remarks>
    public virtual Task<IGenericResult<IReadOnlyList<TService>>> Get(CancellationToken cancellationToken = default)
        => ResolveAll(Admit, cancellationToken);

    /// <summary>Gets every member <paramref name="admit"/> admits; it is asked in place of <see cref="Admit"/>.</summary>
    /// <param name="admit">Admits a member or leaves it out.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The members built.</returns>
    protected async Task<IGenericResult<IReadOnlyList<TService>>> ResolveAll(
        Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit, CancellationToken cancellationToken = default)
    {
        ServiceLogger.GettingAllServices(_logger, GetType().Name);

        if (_domainConfigurationProvider is null)
        {
            return GenericResult<IReadOnlyList<TService>>.Failure(
                ServicesResultCodes.ByName("NoDomainConfigurationProvider"),
                _logger,
                ResultDetails.Create("Identifier", "(all)"));
        }

        var configurations = await (ReadOptions.FillsMembers
            ? _domainConfigurationProvider.Get(cancellationToken)
            : _domainConfigurationProvider.Get(ConfigurationLevels.WholeAggregate, ReadOptions, cancellationToken)).ConfigureAwait(false);
        if (!configurations.IsSuccess || configurations.Value is null)
            return configurations.ToNewResult<IReadOnlyList<TService>>();

        var services = new List<TService>(configurations.Value.Count);
        foreach (var configuration in configurations.Value)
        {
            // A member refused for a fact about itself (a disabled connection) is not a failure of the list: it is
            // left out, and the log says so. A member that is admitted and then fails to build still fails the list.
            var admitted = await admit(configuration, cancellationToken).ConfigureAwait(false);
            if (!admitted.IsSuccess)
            {
                ServiceLogger.DomainMemberNotAdmitted(_logger, GetType().Name, configuration.Name, admitted.FailureReason().Message);
                continue;
            }

            var created = await Construct(configuration, configuration.Name, cancellationToken).ConfigureAwait(false);
            if (!created.IsSuccess || created.Value is null)
            {
                ServiceLogger.DomainMemberBuildFailed(_logger, GetType().Name, configuration.Name);
                return created.ToNewResult<IReadOnlyList<TService>>();
            }

            services.Add(created.Value);
        }

        ServiceLogger.AllServicesBuilt(_logger, GetType().Name, services.Count);
        return GenericResult<IReadOnlyList<TService>>.Success(services);
    }

    /// <inheritdoc />
    public virtual Task<IGenericResult<TService>> Get(IGenericConfiguration configuration, CancellationToken cancellationToken = default)
        => Resolve(configuration, Admit, cancellationToken);

    /// <summary>Builds a member from the configuration handed in, admitted by <paramref name="admit"/> in place of <see cref="Admit"/>.</summary>
    /// <param name="configuration">The member's configuration.</param>
    /// <param name="admit">Admits or refuses the member before it is built.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member built, or the refusal.</returns>
    protected Task<IGenericResult<TService>> Resolve(
        IGenericConfiguration configuration, Func<TConfiguration, CancellationToken, Task<IGenericResult>> admit, CancellationToken cancellationToken = default)
    {
        if (configuration is not TConfiguration typed)
        {
            return Task.FromResult(GenericResult<TService>.Failure(
                ServicesResultCodes.ByName("InvalidConfigurationType"),
                _logger,
                ResultDetails.Create("ExpectedType", typeof(TConfiguration).Name,
                                     "ActualType", configuration?.GetType().Name ?? LogPlaceholders.Null)));
        }

        // A member is identified by name everywhere else here, and an implementation provider may key
        // what it builds by the same name. A configuration without one cannot be resolved.
        if (string.IsNullOrWhiteSpace(typed.Name))
        {
            return Task.FromResult(GenericResult<TService>.Failure(
                ServicesResultCodes.ByName("ConfigurationNotFound"),
                _logger,
                ResultDetails.Create("Identifier", "(unnamed)",
                                     "ConfigurationType", typed.GetType().Name)));
        }

        return Create(typed, typed.Name, admit, cancellationToken);
    }

}
