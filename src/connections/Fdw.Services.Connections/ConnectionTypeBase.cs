using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Fdw.Services.Abstractions;
using Fdw.Services.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Schema.Ddl;
using Fdw.ServiceTypes;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Validation;

namespace Fdw.Services.Connections;

/// <summary>
/// Base class for connection service type definitions that inherit from ServiceTypeBase.
/// Provides metadata, factory creation, and the capabilities a connection kind declares.
/// </summary>
/// <typeparam name="TService">The connection service interface type.</typeparam>
/// <typeparam name="TFactory">The factory type for creating connection service instances.</typeparam>
/// <typeparam name="TConfiguration">The typed body configuration type (e.g. MsSqlConnectionConfiguration).
/// Must implement <see cref="IGenericConfiguration"/> — no longer required to extend <see cref="IConnectionImplementationConfiguration"/>
/// after the parent/typed-body split.</typeparam>
public abstract class ConnectionTypeBase<TService, TFactory, TConfiguration> :
    ServiceTypeBase<TService, TFactory, TConfiguration>,
    IConnectionType<TService, TConfiguration, TFactory>
    where TService : IGenericConnection
    where TConfiguration : class, IGenericConfiguration
    where TFactory : IConnectionFactory<TService, TConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionTypeBase{TService,TFactory,TConfiguration}"/> class.
    /// </summary>
    /// <param name="name">The name of this connection service type.</param>
    /// <param name="sectionName">The configuration section name</param>
    /// <param name="displayName">The display name for this service type.</param>
    /// <param name="description">The description of what this service type provides.</param>
    /// <param name="category">The category for this connection type. Every connection type names its own (FDW-3580).</param>
    /// <param name="defaultContainerName">The default container name for this connection type.</param>
    protected ConnectionTypeBase(
        string name,
        string sectionName,
        string displayName,
        string description,
        string category,
        string defaultContainerName = "")
        : base(name, sectionName, displayName, description, category,
               defaultDataStoreName: () => PlatformConnection.Name,
               defaultPathName: "conn",
               defaultContainerName: defaultContainerName)
    {
        _endpointBehavior = new ConnectionEndpointBehavior(typeof(TConfiguration));
        _authenticationDeclared = new Lazy<bool>(ApplyAuthenticationDeclaration);
    }

    private readonly ConnectionEndpointBehavior _endpointBehavior;
    private readonly Lazy<bool> _authenticationDeclared;

    /// <summary>
    /// Gets what this kind states about the authentication values its configuration holds: <see cref="ConnectionAuthentication{TConfiguration}.None"/>
    /// when it holds none, or <see cref="ConnectionAuthentication{TConfiguration}.Of"/> naming the dictionary and the authentication
    /// method it belongs to (FDW-4607).
    /// </summary>
    /// <remarks>
    /// Why abstract: a kind that forgot to say would leave its authentication dictionary without the unexpected-key refusal, so every
    /// kind states its position and one that does not will not compile. Why applied on the first read of <see cref="EndpointBehavior"/>
    /// and not in the constructor: the member is read after the kind is built, never from this constructor. A kind that declares
    /// <c>None</c> and has a string dictionary is refused wherever the configuration is created or updated.
    /// </remarks>
    protected abstract ConnectionAuthentication<TConfiguration> EndpointAuthenticationDeclaration { get; }

    private bool ApplyAuthenticationDeclaration()
    {
        var declaration = EndpointAuthenticationDeclaration;
        if (declaration.DictionaryProperty is { } property && declaration.Method is { } method)
        {
            _endpointBehavior.Authentication(
                property,
                Name,
                configuration => method((TConfiguration)(object)configuration),
                declaration.SharedProperties is { } shared ? configuration => shared((TConfiguration)(object)configuration) : null);
            return true;
        }

        if (declaration.UndeclaredDictionaries is { Count: > 0 } undeclared)
            _endpointBehavior.Validate((_, logger) => Failure.From(ConnectionEndpointBehaviorLog<ConnectionTypeBase<TService, TFactory, TConfiguration>>.AuthenticationNotDeclared(logger.ForOwner<ConnectionTypeBase<TService, TFactory, TConfiguration>>(), Name, string.Join(", ", undeclared))));

        return true;
    }

    /// <summary>
    /// Gets the schema discovery options this connection kind offers. Defaults to
    /// <see cref="NoneSchemaDiscovery"/> alone: the kind cannot discover.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why a populated default rather than an empty list: "this kind cannot discover" is a declared
    /// member (<see cref="NoneSchemaDiscovery"/>), not an absence. An empty list would be
    /// indistinguishable from a kind that forgot to declare its options. There is no companion
    /// <c>bool</c>; support is read off these members.
    /// </para>
    /// <para>
    /// A kind that can discover overrides this with its strategies and <see cref="NoneSchemaDiscovery"/>
    /// (so one of its connections can decline), and implements <c>ISchemaDiscovery</c> to perform them.
    /// This base no longer implements <c>ISchemaDiscovery</c>: it used to, with a discovery that returned
    /// no containers, so every kind looked discoverable and discovering an unsupported one reported an
    /// empty store instead of failing.
    /// </para>
    /// </remarks>
    public virtual IReadOnlyList<ISchemaDiscoveryType> SupportedDiscoveryTypes =>
        [SchemaDiscoveryTypes.None];

    /// <inheritdoc/>
    /// <remarks>
    /// The empty kind the collection returns for a name nobody registered is refused first: its members are stubbed with <see langword="default"/>, so
    /// calling the hook on it would be a <see cref="NullReferenceException"/> and not an answer. A factory that is not this kind's is refused naming both. The rest is the kind's own, in
    /// <see cref="BuildImplementationProvider"/>, which every kind states and none inherits.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> ImplementationProvider(
        IConnectionFactory factory, ISecretManagerProvider secretManagers, ILoggerFactory? loggerFactory)
    {
        var logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger(GetType().Name);
        if (ReferenceEquals(this, ConnectionTypes.NotFound))
        {
            return Failure.From(Results.ConnectionsResultCodes.ByName("ConnectionKindNotRegistered"), logger,
                ResultDetails.Create("connectionType", Name));
        }

        if (factory is not TFactory typed)
        {
            return Failure.From(Results.ConnectionsResultCodes.ByName("ConnectionFactoryOfAnotherKind"), logger,
                ResultDetails.Create(
                    "connectionType", Name,
                    "expectedFactory", typeof(TFactory).Name,
                    "givenFactory", factory.GetType().Name));
        }

        return BuildImplementationProvider(typed, secretManagers, loggerFactory);
    }

    /// <summary>
    /// Builds the provider of this kind that turns a connection's configuration into a connection.
    /// </summary>
    /// <param name="factory">The kind's own factory.</param>
    /// <param name="secretManagers">The provider the kind's provider reads a connection's secret from.</param>
    /// <param name="loggerFactory">Where the provider logs its refusals; nothing is logged when it is absent.</param>
    /// <returns>The provider, or the coded failure that says why this kind cannot build one.</returns>
    /// <remarks>Abstract so every kind states it: a kind that forgot cannot build a provider that reads no secret and is taken for one that does.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> BuildImplementationProvider(
        TFactory factory, ISecretManagerProvider secretManagers, ILoggerFactory? loggerFactory);

    /// <inheritdoc/>
    /// <remarks>
    /// Why this refuses: a kind that says nothing offers no DDL dialect, and the answer is the coded refusal
    /// <c>DdlDialectNotOffered</c> naming the kind, not another engine's text (FDW-5959). A kind that has a generator for its
    /// engine overrides this and returns it, so the engine's text stays in the connection implementation.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result<IDdlGenerator> DdlGenerator(ILogger logger) =>
        Failure.From(Results.ConnectionsResultCodes.ByName("DdlDialectNotOffered"), logger,
            ResultDetails.Create("connectionType", Name));

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this kind's own configuration and asks <see cref="DecideHostIdentity"/>. A configuration of
    /// another kind cannot be answered for, so it is refused rather than read as "no".
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<bool> UsesHostIdentity(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return DecideHostIdentity(typed, logger);

        return Failure.From(Results.ConnectionsResultCodes.ByName("HostIdentityUndetermined"), logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which connection type '{Name}' reads"));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this kind's own configuration and asks <see cref="DecideAddressesCalled"/>. A configuration of
    /// another kind cannot be answered for, so it is refused rather than read as "calls nothing".
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IReadOnlyList<Uri>> AddressesCalled(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return DecideAddressesCalled(typed, logger);

        return Failure.From(
            Results.ConnectionsResultCodes.ByName("CalledAddressesUndetermined"),
            logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which connection type '{Name}' reads"));
    }

    /// <summary>
    /// Decides which addresses a connection of this kind, configured as <paramref name="configuration"/>, would call.
    /// </summary>
    /// <param name="configuration">The connection's configuration, already this kind's own.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The addresses, or a <c>CalledAddressesUndetermined</c> failure naming why they cannot be given.</returns>
    /// <remarks>
    /// Abstract so every kind states it; a kind that calls no http or https address says so with an empty list (FDW-9221).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<IReadOnlyList<Uri>> DecideAddressesCalled(TConfiguration configuration, ILogger logger);

    /// <summary>
    /// Decides whether a connection of this kind, configured as <paramref name="configuration"/>, presents the
    /// host's own identity.
    /// </summary>
    /// <param name="configuration">The connection's configuration, already this kind's own.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The answer, or a <c>HostIdentityUndetermined</c> failure naming why it cannot be given.</returns>
    /// <remarks>
    /// Abstract so every kind states it; there is no answer a kind inherits by saying nothing. A kind with
    /// authentication methods asks the method its configuration names; a kind with none states the fact itself.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<bool> DecideHostIdentity(TConfiguration configuration, ILogger logger);

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this kind's own configuration and asks <see cref="DescribeCredentials"/>. A configuration of another
    /// kind cannot be answered for, so it is refused rather than read as "no credentials".
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<ConnectionCredentialSlots> CredentialSlots(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return DescribeCredentials(typed, logger);

        return Failure.From(Results.ConnectionsResultCodes.ByName("CredentialsUndetermined"), logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which connection type '{Name}' reads"));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this kind's own configuration and asks <see cref="DecideReadsStoredSecret"/>. A configuration of another kind cannot be
    /// answered for, so it is refused rather than read as "reads none".
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<bool> ReadsStoredSecret(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return DecideReadsStoredSecret(typed, logger);

        return Failure.From(Results.ConnectionsResultCodes.ByName("CredentialsUndetermined"), logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which connection type '{Name}' reads"));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(120001)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result RequireCredentials(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        var reads = ReadsStoredSecret(configuration, logger);
        if (!reads.HasSucceeded(out var readsSecret))
            return reads.PassUp();
        if (!readsSecret)
            return Result.Succeeded();

        var slots = CredentialSlots(configuration, logger);
        if (!slots.HasSucceeded(out var stated) || stated is null)
            return slots.PassUp();

        return stated.MissingRequiredFields.Count == 0
            ? Result.Succeeded()
            : Failure.From(Results.ConnectionsResultCodes.ByName("CredentialNotSet"), logger,
                ResultDetails.Create("name", configuration.Name, "method", stated.Method, "missing", string.Join(", ", stated.MissingRequiredFields)));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this kind's own configuration and asks <see cref="BindCredentialReferences"/>; a configuration of
    /// another kind is refused.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result BindCredentials(
        IConnectionImplementationConfiguration configuration,
        string secretManagerName,
        IReadOnlyDictionary<string, string> secretKeyByField,
        ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return BindCredentialReferences(typed, secretManagerName, secretKeyByField, logger);

        return Failure.From(Results.ConnectionsResultCodes.ByName("CredentialsUndetermined"), logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which connection type '{Name}' reads"));
    }

    /// <summary>
    /// Reads which stored credentials a connection of this kind, configured as <paramref name="configuration"/>, uses
    /// and which of them it has.
    /// </summary>
    /// <param name="configuration">The connection's configuration, already this kind's own.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The slots, or a <c>CredentialsUndetermined</c> failure naming why they cannot be read.</returns>
    /// <remarks>
    /// Abstract so every kind states it. A kind with authentication methods asks the method its configuration names
    /// for its <c>CredentialFields</c>; a kind with none answers <see cref="ConnectionCredentialSlots.None"/>.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<ConnectionCredentialSlots> DescribeCredentials(TConfiguration configuration, ILogger logger);

    /// <summary>
    /// Says whether a connection of this kind, configured as <paramref name="configuration"/>, reads a stored secret.
    /// </summary>
    /// <param name="configuration">The connection's configuration, already this kind's own.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// Whether the authentication method it names has a secret credential. A connection that names no method answers
    /// <see langword="false"/> here and is still refused by <see cref="DescribeCredentials"/>; a method the kind does not know is a
    /// <c>CredentialsUndetermined</c> failure.
    /// </returns>
    /// <remarks>
    /// Abstract so every kind states it, as it states <see cref="DecideHostIdentity"/>: a kind with no authentication methods answers
    /// <see langword="false"/>, and a kind with some asks the method its configuration names (FDW-6387).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<bool> DecideReadsStoredSecret(TConfiguration configuration, ILogger logger);

    /// <summary>
    /// Points a connection of this kind at the secrets the server stored for its credential fields.
    /// </summary>
    /// <param name="configuration">The connection's configuration, already this kind's own; changed in place.</param>
    /// <param name="secretManagerName">The secret manager the credentials were stored in.</param>
    /// <param name="secretKeyByField">The secret stored for each credential field.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or a <c>CredentialsUndetermined</c> failure when this kind cannot take them.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result BindCredentialReferences(
        TConfiguration configuration,
        string secretManagerName,
        IReadOnlyDictionary<string, string> secretKeyByField,
        ILogger logger);

    /// <summary>
    /// Gets the command capabilities this connection supports.
    /// Returns an empty list by default — override in connection types that can act as a
    /// pipeline data source or destination (e.g., <c>MsSqlConnectionType</c>,
    /// <c>HttpConnectionType</c>, <c>FileConnectionType</c>).
    /// </summary>
    /// <remarks>
    /// Why virtual/empty: not every connection type is a data source. Notification sinks,
    /// health-check endpoints, etc. are connections but cannot act as pipeline sources.
    /// Returning an empty list lets the builder hide the capability picker entirely
    /// rather than rendering an empty (and confusing) dropdown.
    /// </remarks>
    public virtual IReadOnlyList<ICommandCapabilityType> SupportedCommands =>
        new List<ICommandCapabilityType>();

    /// <summary>
    /// Gets the default response format for containers reached through this transport when a
    /// container declares no explicit <c>Format</c> (e.g. Http → Json, MsSql → Tabular).
    /// </summary>
    /// <remarks>
    /// Why <see cref="FormatTypes.NotFound"/> base: there is no universally-correct default format,
    /// so the base does NOT invent one. A transport that parses responses MUST override this to
    /// declare its default; a container with no Format under a transport that declares none fails
    /// loud rather than silently defaulting to Tabular (no-fallback rule).
    /// </remarks>
    public virtual IFormatType DefaultResponseFormat => FormatTypes.NotFound;

    /// <summary>
    /// Gets the names of the data store types this kind of connection can back. A kind overrides this to declare
    /// them, for example <c>["FileSystem"]</c> for a transport that carries files.
    /// </summary>
    /// <remarks>
    /// The default is the kind's own name, so a kind with a data store type of the same name needs nothing.
    /// </remarks>
    protected virtual IReadOnlyList<string> DataStoreTypeNames => [Name];

    /// <inheritdoc />
    /// <remarks>
    /// Selected from <see cref="DataStoreTypes.All"/>, so a type this deployment did not register is never offered.
    /// </remarks>
    public IReadOnlyList<string> SupportedDataStoreTypes =>
        [.. DataStoreTypeNames.Where(n => DataStoreTypes.All().Any(d => string.Equals(d.Name, n, StringComparison.Ordinal)))];

    /// <inheritdoc />
    /// <remarks>
    /// The default reads and writes <typeparamref name="TConfiguration"/> directly, so a kind with no
    /// endpoint code of its own can be created, read and updated. A kind adds what is genuinely its own
    /// from its constructor with <see cref="EndpointAlias"/>, <see cref="EndpointMask"/> and
    /// <see cref="EndpointValidation(Func{TConfiguration, ILogger, Result})"/> or
    /// <see cref="EndpointValidation(FdwConfigurationValidator{TConfiguration})"/>; a kind that needs different handling altogether overrides this.
    /// </remarks>
    public virtual IConnectionEndpointBehavior<IConnectionImplementationConfiguration> EndpointBehavior
    {
        get
        {
            // The kind's authentication declaration is applied once, here, after the kind is built (FDW-4607).
            _ = _authenticationDeclared.Value;
            return _endpointBehavior;
        }
    }

    /// <summary>
    /// Accepts a deprecated flat request field for one of this kind's configuration properties, so
    /// existing clients keep working while they move to the typed <c>configuration</c> body.
    /// </summary>
    /// <param name="field">The old request field (for example <c>baseUrl</c>).</param>
    /// <param name="property">The <typeparamref name="TConfiguration"/> property it sets (for example <c>Root</c>).</param>
    protected void EndpointAlias(string field, string property) => _endpointBehavior.Alias(field, property);

    /// <summary>
    /// Says which entries of one of this kind's string dictionaries are secret. Without it every entry of
    /// that dictionary is shown masked.
    /// </summary>
    /// <param name="dictionaryProperty">The <typeparamref name="TConfiguration"/> property holding the dictionary.</param>
    /// <param name="mask">Returns the entries with the secret ones replaced by <see cref="ConnectionSecretMask.Value"/>.</param>
    protected void EndpointMask(
        string dictionaryProperty,
        Func<TConfiguration, IReadOnlyDictionary<string, string?>, IDictionary<string, string?>> mask)
        => _endpointBehavior.MaskEntries(dictionaryProperty, (configuration, entries) => mask((TConfiguration)(object)configuration, entries));

    /// <summary>Adds a rule this kind's configuration must pass before it is created or updated.</summary>
    /// <param name="rule">Returns a failure, with its own logged message, to refuse the configuration.</param>
    protected void EndpointValidation(Func<TConfiguration, ILogger, Result> rule)
        => _endpointBehavior.Validate((configuration, logger) => rule((TConfiguration)(object)configuration, logger));

    /// <summary>
    /// Adds this kind's own configuration validator as a rule the configuration must pass before it is created or updated, so the members
    /// the validator states (a required value, a positive number) are refused where the person made the mistake, with the member named,
    /// rather than when the connection is first built (FDW-3338).
    /// </summary>
    /// <param name="validator">The validator of this kind's configuration class; every failed rule is named in the refusal.</param>
    protected void EndpointValidation(FdwConfigurationValidator<TConfiguration> validator)
        => _endpointBehavior.ValidateWith(validator, Name);

    /// <summary>
    /// Gets the session contexts this connection kind supports. Defaults to the members of
    /// <see cref="NoSessionContextTypes"/> — the kind has no session-context concept.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why a virtual property rather than a constructor parameter: <c>NoSessionContextTypes.All()</c>
    /// is not a compile-time constant, so it cannot be an optional parameter's default. An optional
    /// parameter would have to be defaulted in the constructor body as
    /// <c>?? NoSessionContextTypes.All()</c> — a forbidden fallback. A virtual property states the
    /// base position directly and lets a kind that has a scheme override it outright.
    /// </para>
    /// <para>
    /// Why the default is a populated collection rather than an empty list: "this kind has no
    /// session-context concept" is a declared member (<c>NoSessionContextTypes</c>'s <c>None</c>),
    /// not an absence. An empty list would be indistinguishable from a kind that forgot to declare
    /// its contexts. There is no companion <c>bool</c> predicate — support is read off these
    /// members and never off a second signal.
    /// </para>
    /// </remarks>
    public virtual IReadOnlyCollection<ISessionContext> SessionContextTypes =>
        NoSessionContextTypes.All();

    /// <inheritdoc />
    /// <remarks>
    /// <para>
    /// Applies the declared scheme's own selection to <see cref="SessionContextTypes"/> and returns
    /// the governing option's token. Nothing here knows which scheme that is — it reads only the
    /// members the kind declared, so a kind that overrides <see cref="SessionContextTypes"/> gets a
    /// correct partition with no further work, and a kind that does not gets the per-tenant token
    /// <c>NoSessionContextTypes</c>'s sole member returns.
    /// </para>
    /// <para>
    /// Why <c>Single</c> and no "none matched" branch: <see cref="ISessionContext.Governs"/> requires
    /// a scheme's options to partition every authentication context exhaustively and exclusively,
    /// so exactly one governs any input. <c>Single</c> states that invariant and throws if a scheme
    /// ever breaks it, rather than quietly picking a winner or inventing a partition — a wrong
    /// partition here silently shares one caller's rows with another, so failing loud is the only
    /// safe response.
    /// </para>
    /// <para>
    /// A scheme needing different selection semantics overrides this method on its connection type;
    /// the base states the common case rather than closing the set.
    /// </para>
    /// </remarks>
    public virtual string CachePartition(IAuthenticationContext? authenticationContext)
        => SessionContextTypes
            .Single(sessionContext => sessionContext.Governs(authenticationContext))
            .CachePartition(authenticationContext);

    /// <inheritdoc />
    /// <remarks>
    /// Selects the same way <see cref="CachePartition"/> does, and for the same reason: the governing
    /// option owns both answers, so both describe the one session the kind would actually apply.
    /// </remarks>
    public virtual TimeSpan MaxCacheDuration(IAuthenticationContext? authenticationContext)
        => SessionContextTypes
            .Single(sessionContext => sessionContext.Governs(authenticationContext))
            .MaxCacheDuration(authenticationContext);

    /// <inheritdoc />
    /// <remarks>
    /// Selects the same way <see cref="CachePartition"/> does: the governing option says whether the caller it stands for is someone
    /// whose empty answer may be kept.
    /// </remarks>
    public virtual bool KeepsEmptyReads(IAuthenticationContext? authenticationContext)
        => SessionContextTypes
            .Single(sessionContext => sessionContext.Governs(authenticationContext))
            .KeepsEmptyReads(authenticationContext);

    // which registers configuration loader using IOptions<List<TConfiguration>> lookup by Name
}
