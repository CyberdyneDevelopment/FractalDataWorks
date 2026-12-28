using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;
using Fdw.Conventions;

namespace Fdw.Services.Configuration;

/// <summary>
/// Supplies the configured members of one domain whose list shows nothing of a member.
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// The domain record is the four properties every domain has. A domain whose members are listed
/// declares a record of its own and derives from <see cref="DomainConfigurationProviderBase{TImplementationConfiguration, TDomain}"/>
/// instead; a domain that does not derives from this and has no logic to put in it.
/// </remarks>
public abstract class DomainConfigurationProviderBase<TImplementationConfiguration>
    : DomainConfigurationProviderBase<TImplementationConfiguration, DomainConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Initializes the provider.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="tableName">The domain table.</param>
    protected DomainConfigurationProviderBase(
        ILogger<DomainConfigurationProviderBase<TImplementationConfiguration>>? logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string tableName)
        : base(logger, gatewayProvider, dataStoreName, pathName, tableName)
    {
    }
}

/// <summary>
/// Supplies the configured members of one domain.
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <typeparam name="TDomain">
/// The domain's record: <see cref="DomainConfiguration"/> for a domain that shows no fields in its
/// list, or a record derived from it that adds the fields its list shows.
/// </typeparam>
/// <remarks>
/// A domain deals with more than one kind of implementation; that is what makes it a domain. Every
/// read of a member is the same three steps written out: read the domain row, take the implementation
/// it names and its own Id, and pass them to the provider registered under that name. The domain
/// record is how the implementation is found, not the answer.
/// <para>
/// Except for a list. The fields a list shows live on the domain row, so <see cref="Get(DomainQuery, CancellationToken)"/>
/// answers a page from the domain table alone -- one query, no implementation consulted. Those fields
/// are the record's properties beyond the four every domain has, found from its mapper rather than
/// named here. Reading a member stamps them onto its implementation; saving a member whose values
/// differ writes a new version of the domain row from them, so the two never disagree.
/// </para>
/// <para>
/// A derived provider supplies a name, a data store, a schema and a table, and nothing else. There
/// is no logic to put in one.
/// </para>
/// </remarks>
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
    : IDomainConfigurationProvider,
      IDomainConfigurationProvider<TImplementationConfiguration>,
      IPlatformOwnedReader<TImplementationConfiguration>,
      IDomainRecordProvider<TDomain>
    where TImplementationConfiguration : IImplementationConfiguration
    where TDomain : DomainConfiguration, new()
{
    private readonly ILogger<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>> _logger;
    private readonly IConfigurationGatewayProvider _gatewayProvider;
    private readonly DomainConfigurationCommand<TDomain> _commands;

    // Keyed by the value a domain row carries in its Implementation column.
    private readonly ConcurrentDictionary<string, IImplementationConfigurationProvider<TImplementationConfiguration>> _implementations
        = new(StringComparer.OrdinalIgnoreCase);

    // The implementations Register refused, by the same key (FDW-8314): a use of one answers why it was refused, never that nothing is registered,
    // and AttachedImplementations answers the first of them, by name, for the host's start check. The refusal is passed on whole (ToNewResult), never its
    // messages copied into a new result, so its chain is kept (FDW015).
    private readonly ConcurrentDictionary<string, IGenericResult> _refusals
        = new(StringComparer.OrdinalIgnoreCase);

    // The record's properties beyond the four every domain has: derived once from its mapper, and the
    // same answer every time.
    private IReadOnlyList<string>? _listFields;

    // The records this provider handed out from a read that stated it leaves the fill out (FDW-7326). The key is the instance, which is sound because every read builds its own
    // records (the implementation provider detaches the rows it reads from the gateway's cache), and it holds no record alive. A record in it is for reading: Save and Update refuse it.
    private readonly ConditionalWeakTable<object, object> _readWithoutFill = [];

    // How many of the rows an ambiguous name matched are listed in the refusal: enough to address each by id.
    private const int MaxAmbiguousIds = 10;

    // The action a write reports when it made the member's domain row: the only time a member is new and so the only time it is placed.
    private const string MintedAction = "minted";
    private const string RenamedAction = "renamed";
    private const string ReusedAction = "reused";
    private const string MovedAction = "moved";

    // Whether the domain row a write ended on kept its keys: only then can rows of the implementation already hang from them. A row written new in the unit
    // (minted, re-versioned, moved) has a key nothing hangs from, so its implementation row is only inserted (FDW-9458).
    private static bool KeepsKeys(string action)
        => string.Equals(action, ReusedAction, StringComparison.Ordinal) || string.Equals(action, RenamedAction, StringComparison.Ordinal);

    // The place of the rows: stated at construction, or read the first time a row is asked for from a place the store states (FDW-9172). A read that fails is not kept.
    private readonly Func<ConfigurationPlace> _place;
    private ConfigurationPlace? _placed;

    /// <summary>Gets the configuration connection this domain's rows live on.</summary>
    public string DataStoreName => Place.DataStoreName;

    /// <summary>Gets the schema this domain's rows live in.</summary>
    public string PathName => Place.PathName;

    private ConfigurationPlace Place => _placed ??= _place();

    /// <summary>Initializes the provider.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="tableName">The domain table.</param>
    protected DomainConfigurationProviderBase(
        ILogger<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>? logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string tableName)
        : this(logger, gatewayProvider, () => new ConfigurationPlace(dataStoreName, pathName), tableName)
    {
    }

    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172).</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="tableName">The domain table.</param>
    protected DomainConfigurationProviderBase(
        ILogger<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>? logger,
        IConfigurationGatewayProvider gatewayProvider,
        Func<ConfigurationPlace> place,
        string tableName)
    {
        _logger = logger ?? NullLogger<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.Instance;
        _gatewayProvider = gatewayProvider;
        _place = place;
        _commands = new DomainConfigurationCommand<TDomain>(tableName, this is IConfigurationTableCarriesTenant);
    }


    /// <inheritdoc/>
    public IGenericResult Register<T>(string name, T implementationConfigurationProvider)
    {
        if (implementationConfigurationProvider is not IImplementationConfigurationProvider<TImplementationConfiguration> typed)
        {
            return Refuse(name, GenericResult.Failure(
                DefaultConfigurationProviderLog.ProviderNotErasable(
                    _logger, name, implementationConfigurationProvider?.GetType().FullName ?? LogPlaceholders.Null)));
        }

        if (typed is IConfigurationWriteParticipant<TImplementationConfiguration> participant)
        {
            // Why here: every domain attaches each implementation it saves through this call, so each is checked once, by being attached, and a
            // type the host never attaches is never checked. Its save and read walk every child list through the list's mapper and save command;
            // a type with neither fails every save and read (FDW-8295), so the provider is refused before it is attached.
            var walked = ConfigurationChildCommands.Check(participant.ConfigurationType, _commands.TableName, name, _logger);
            if (walked.IsFailure)
                return Refuse(name, walked);

            // What a read and a save set on the types (FDW-8590): a property the mapper cannot set is refused here, where it can be known, and not skipped at the first read.
            var settable = CheckSettable(participant.ConfigurationType, name);
            if (settable.IsFailure)
                return Refuse(name, settable);

            participant.AttachDomain(_commands.TableName);
        }

        _refusals.TryRemove(name, out _);
        _implementations[name] = typed;
        DefaultConfigurationProviderLog.TypedProviderRegistered(_logger, typeof(TImplementationConfiguration).Name, name);
        return GenericResult.Success();
    }

    // The domain record type and the implementation type, judged by what a read and a save set on them: a page copies every property of the domain record, and the list
    // fields travel between the domain row and the implementation record. A type with no mapper is left to the checks that find that; this finds init-only.
    private IGenericResult CheckSettable(Type? configurationType, string implementation)
    {
        var domain = PocoMapperCollection.ByName(typeof(TDomain).Name);
        if (domain != PocoMapperCollection.NotFound && domain.InitOnlyPropertyNames.Count > 0)
            return GenericResult.Failure(DefaultConfigurationProviderLog.DomainRecordInitOnly(
                _logger, _commands.TableName, implementation, typeof(TDomain).Name, string.Join(", ", domain.InitOnlyPropertyNames)));

        var mapper = configurationType is null ? PocoMapperCollection.NotFound : PocoMapperCollection.ByName(configurationType.Name);
        var fields = ListFields();
        if (mapper == PocoMapperCollection.NotFound || fields.IsFailure)
            return GenericResult.Success();

        var unsettable = fields.Value!.Where(field => mapper.InitOnlyPropertyNames.Contains(field, StringComparer.Ordinal)).ToList();
        return unsettable.Count == 0
            ? GenericResult.Success()
            : GenericResult.Failure(DefaultConfigurationProviderLog.ListFieldsInitOnly(
                _logger, _commands.TableName, implementation, mapper.TargetType.Name, string.Join(", ", unsettable)));
    }

    /// <inheritdoc/>
    public IGenericResult<IImplementationConfigurationProvider<TImplementationConfiguration>> Implementation(string implementationName)
    {
        if (_implementations.TryGetValue(implementationName, out var provider))
            return GenericResult<IImplementationConfigurationProvider<TImplementationConfiguration>>.Success(provider);

        return _refusals.TryGetValue(implementationName, out var refusal)
            ? refusal.ToNewResult<IImplementationConfigurationProvider<TImplementationConfiguration>>()
            : GenericResult<IImplementationConfigurationProvider<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ImplementationNotRegistered(_logger, typeof(TImplementationConfiguration).Name, implementationName));
    }

    /// <inheritdoc/>
    public IGenericResult AttachedImplementations()
        => _refusals.IsEmpty
            ? GenericResult.Success()
            : _refusals.OrderBy(refusal => refusal.Key, StringComparer.OrdinalIgnoreCase).First().Value;

    // Records a refused attach under its name and answers it: the provider is not attached, and a later use of the name answers this refusal.
    private IGenericResult Refuse(string name, IGenericResult refusal)
    {
        _implementations.TryRemove(name, out _);
        _refusals[name] = refusal;
        return refusal;
    }

    // What a use of an implementation nothing is attached under answers: the refusal Register recorded for it, passed on whole, or that no provider is registered.
    private IGenericResult Unattached(string memberName, string? implementationName)
        => implementationName is not null && _refusals.TryGetValue(implementationName, out var refusal)
            ? refusal
            : GenericResult.Failure(DefaultConfigurationProviderLog.NoImplementationProvider(_logger, memberName, implementationName ?? LogPlaceholders.None));

    /// <inheritdoc/>
    public Task<IGenericResult<TImplementationConfiguration>> Get(string name, CancellationToken ct = default)
        => Get(name, ConfigurationLevels.WholeAggregate, ct);

    /// <inheritdoc/>
    public Task<IGenericResult<TImplementationConfiguration>> Get(string name, int levels, CancellationToken ct = default)
        => Get(name, levels, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    public async Task<IGenericResult<TImplementationConfiguration>> Get(string name, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var row = await DomainRowByName(name, ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<TImplementationConfiguration>();
        return row.Value is not { } member
            ? GenericResult<TImplementationConfiguration>.Success(default!)
            : await ComposeOne(member, provider => provider.Get(member.Id, levels, ct), levels, null, options, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IGenericResult<TImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, CancellationToken ct = default)
        => Get(name, levels, narrowing, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    public async Task<IGenericResult<TImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var row = await DomainRowByName(name, ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<TImplementationConfiguration>();
        return row.Value is not { } member
            ? GenericResult<TImplementationConfiguration>.Success(default!)
            : await ComposeOne(member, provider => provider.Get(member.Id, levels, narrowing, ct), levels, null, options, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a current member of this name is in the domain table, without reading its implementation. A read by name answers nothing both when there is no
    /// member and when the member's implementation holds no record; a caller to whom those differ asks this.
    /// </summary>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Whether the member is there, or the failure of the read.</returns>
    protected async Task<IGenericResult<bool>> HasDomainRow(string name, CancellationToken ct = default)
    {
        var row = await DomainRowByName(name, ct).ConfigureAwait(false);
        return row.IsFailure ? row.ToNewResult<bool>() : GenericResult<bool>.Success(row.Value is not null);
    }

    /// <inheritdoc/>
    public string Container => PathName + "." + _commands.TableName;

    /// <inheritdoc/>
    /// <remarks>
    /// One query on the domain table for a member that is there: the implementation is never read, so a record that cites a member can ask cheaply. A second
    /// query, across every version of the row, runs only when the first found none, to tell a retired member from one that was never there (FDW-6221).
    /// </remarks>
    public async Task<IGenericResult<ICitedState>> StateOf(Guid id, CancellationToken cancellationToken = default)
    {
        var current = await DomainRow(_commands.Get(DataStoreName, PathName, id), id.ToString(), cancellationToken).ConfigureAwait(false);
        if (current.IsFailure) return current.ToNewResult<ICitedState>();
        if (current.Value is not null) return GenericResult<ICitedState>.Success(CitedStates.Current);

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<ICitedState>();

        var versions = await gateway.Value!.Execute<IEnumerable<TDomain>>(_commands.ListVersions(DataStoreName, PathName, id), Target, cancellationToken).ConfigureAwait(false);
        if (!versions.IsSuccess) return versions.ToNewResult<ICitedState>();

        return GenericResult<ICitedState>.Success(versions.Value is not null && versions.Value.Any() ? CitedStates.Retired : CitedStates.Absent);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One read of the domain table's own tenant column, by the generic row reader (as <c>PipelineTenants</c> reads a pipeline's), through the caller's view of the
    /// configuration store: a member the caller cannot see is one that is not there. Virtual so a domain that already reads its owner's tenant answers with that read.
    /// </remarks>
    public virtual async Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)
    {
        var asked = await new ConfigurationRowReader(_gatewayProvider, DataStoreName, PathName, _commands.TableName, _logger).Page(
            new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = id }, ["RowId"], 0, 1, true, cancellationToken).ConfigureAwait(false);
        if (asked.IsFailure || asked.Value is not { } rows)
        {
            return asked.ToNewResult<Guid>();
        }

        if (rows.SingleOrDefault() is not { } row)
        {
            return GenericResult<Guid>.Failure(
                ServicesResultCodes.ByName("CitedMemberTenantNotStated"), _logger, ResultDetails.Create("id", id, "container", Container, "reason", "no current row has the id"));
        }

        return RowIdentifier(row, "TenantId", id, "the row states no tenant");
    }

    // The identifier a row's column states; a failure, with a fixed text, when it states none or states something that is not an identifier.
    private IGenericResult<Guid> RowIdentifier(ConfigurationRow row, string column, Guid id, string noneReason)
    {
        try
        {
            return row.Identifier(column) is { } stated ? GenericResult<Guid>.Success(stated) : TenantUnavailable(id, noneReason);
        }
        catch (InvalidOperationException problem)
        {
            // The exception text of an open reader can carry the stored value, so the refusal says a fixed thing and the exception goes to the log.
            DefaultConfigurationProviderLog.DomainTenantNotAnIdentifier(_logger, problem, Container, id);
            return TenantUnavailable(id, $"the row's {column} is not an identifier");
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One read of the current rows of the name through the generic row reader, which sees what the caller's session sees (the system context sees every tenant's), then the
    /// member of the one row a platform tenant owns, read whole but without the members another domain supplies, such as a description (FDW-10803). A row of any other tenant is never counted: a tenant that
    /// states a member of this name changes nothing for a caller that asks for the platform's. No row is chosen when none is the platform's: none is a success with no value.
    /// </remarks>
    public async Task<IGenericResult<TImplementationConfiguration>> GetPlatformOwned(string name, CancellationToken ct = default)
    {
        var owned = await PlatformOwnedMemberId(name, ct).ConfigureAwait(false);
        if (owned.IsFailure)
            return owned.ToNewResult<TImplementationConfiguration>();

        return owned.Value is { } member
            ? await Get(member, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false)
            : GenericResult<TImplementationConfiguration>.Success(default!);
    }

    /// <summary>
    /// Selects the platform's own member of a name: the durable id of the one current row of the name that a platform tenant owns (FDW-9322).
    /// </summary>
    /// <remarks>
    /// The selection of <see cref="GetPlatformOwned"/>, apart from the read of the member it selects, so the choice of row can be proved on its own. A row of any other tenant is
    /// never counted. A success with no value when no row is the platform's; a failure when the read failed, a row states no usable tenant, or more than one platform tenant owns a row.
    /// </remarks>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The member's id, none, or the refusal.</returns>
    protected async Task<IGenericResult<Guid?>> PlatformOwnedMemberId(string name, CancellationToken ct)
    {
        var named = await new ConfigurationRowReader(_gatewayProvider, DataStoreName, PathName, _commands.TableName, _logger).All(
            new FilterCondition { PropertyName = _commands.NameColumnName, Operator = FilterOperators.ByName("Equal"), Value = name }, ct).ConfigureAwait(false);
        if (named.IsFailure || named.Value is not { } rows)
            return named.ToNewResult<Guid?>();

        var platform = new List<Guid>();
        foreach (var row in rows)
        {
            var member = RowIdentifier(row, _commands.IdColumnName, Guid.Empty, "the row states no id");
            if (member.IsFailure)
                return member.ToNewResult<Guid?>();

            var owner = RowIdentifier(row, "TenantId", member.Value, "the row states no tenant");
            if (owner.IsFailure)
                return owner.ToNewResult<Guid?>();

            if (PlatformTenants.Owns(owner.Value))
                platform.Add(member.Value);
        }

        if (platform.Count == 0)
            return GenericResult<Guid?>.Success(null);

        if (platform.Count > 1)
            return GenericResult<Guid?>.Failure(
                ServicesResultCodes.ByName("ConfigurationNameAmbiguous"), _logger,
                ResultDetails.Create("type", typeof(TImplementationConfiguration).Name, "name", name, "count", platform.Count)
                    .With("ids", string.Join(", ", platform.Take(MaxAmbiguousIds).Select(id => id.ToString("D", CultureInfo.InvariantCulture)))));

        return GenericResult<Guid?>.Success(platform[0]);
    }

    private IGenericResult<Guid> TenantUnavailable(Guid id, string reason) =>
        GenericResult<Guid>.Failure(
            ServicesResultCodes.ByName("CitedMemberTenantUnavailable"), _logger, ResultDetails.Create("id", id, "container", Container, "reason", reason));

    /// <inheritdoc/>
    public Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, CancellationToken ct = default)
        => Get(id, ConfigurationLevels.WholeAggregate, ct);

    /// <inheritdoc/>
    public Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, int levels, CancellationToken ct = default)
        => Get(id, levels, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    public async Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var row = await DomainRow(_commands.Get(DataStoreName, PathName, id), id.ToString(), ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<TImplementationConfiguration>();
        return row.Value is not { } member
            ? GenericResult<TImplementationConfiguration>.Success(default!)
            : await ComposeOne(member, provider => provider.Get(member.Id, levels, ct), levels, null, options, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var row = await DomainRow(_commands.Get(DataStoreName, PathName, id), id.ToString(), ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<TImplementationConfiguration>();
        return row.Value is not { } member
            ? GenericResult<TImplementationConfiguration>.Success(default!)
            : await ComposeOne(member, provider => provider.Get(member.Id, levels, narrowing, ct), levels, null, options, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, DateTimeOffset asOf, CancellationToken ct = default)
    {
        var row = await DomainRow(_commands.Get(DataStoreName, PathName, id, asOf), id.ToString(), ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<TImplementationConfiguration>();

        // The instant reaches the implementation read too, or the answer mixes two versions.
        return row.Value is not { } member
            ? GenericResult<TImplementationConfiguration>.Success(default!)
            : await ComposeOne(member, provider => provider.Get(member.Id, asOf, ct), ConfigurationLevels.WholeAggregate, asOf, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IGenericResult<ConfigurationPage<TImplementationConfiguration>>> Get(int skip, int take, int levels, CancellationToken ct = default)
        => Get(skip, take, levels, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    /// <remarks>
    /// The page's domain rows are read in one query, with one row past the page: that row is how the
    /// page knows another follows, without counting the domain. Each member is composed only when the
    /// caller reaches it, so a caller streaming the page to a client holds one composed member at a time.
    /// A caller that states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/> gets the members as their own rows hold them: the provider's read
    /// observer is not called, so what it fills from another domain is not read (FDW-6124).
    /// </remarks>
    public async Task<IGenericResult<ConfigurationPage<TImplementationConfiguration>>> Get(
        int skip, int take, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (skip < 0)
            return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(skip), skip));
        if (take is < 1 or int.MaxValue)
            return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(take), take));
        if (levels < 0)
            return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<ConfigurationPage<TImplementationConfiguration>>();

        var rows = await ListRows(gateway.Value!, _commands.List(DataStoreName, PathName, skip, take + 1), JoinsComposedText(options), take, ct).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } found) return rows.ToNewResult<ConfigurationPage<TImplementationConfiguration>>();
        if (found.Rows is not { } read)
            return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.DomainPageReturnedNoResult(_logger, typeof(TImplementationConfiguration).Name, skip, take));

        // Left out before the page is handed over, so the members left out are on this result and not found only while the page is read (FDW-8360).
        var (attached, leftOut) = LeaveOutUnattached(read.Take(take));
        return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Success(
            new ConfigurationPage<TImplementationConfiguration>(skip, take, read.Count > take, fail => Members(attached, levels, options, found.Texts, fail, ct)),
            leftOut);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One query answers the page: the store filters, orders and pages the domain table, and no
    /// implementation is read. The page asks for one row past the take, which is how it knows another
    /// follows; a total is a second query, made only when the caller asked. The ordering is completed
    /// with the container's declared keys, read from its configuration, so consecutive pages neither
    /// overlap nor skip a row.
    /// </remarks>
    public async Task<IGenericResult<ConfigurationPage<TDomain>>> Get(DomainQuery query, CancellationToken ct = default)
    {
        var queried = await QueriedRows(query, this is IConfigurationOwnText<TDomain>, ct).ConfigureAwait(false);
        if (queried.IsFailure || queried.Value is not { } found) return queried.ToNewResult<ConfigurationPage<TDomain>>();

        var total = await Total(found.Gateway, found.Asked, ct).ConfigureAwait(false);
        if (total.IsFailure) return total.ToNewResult<ConfigurationPage<TDomain>>();

        var filled = await FilledDomainPage(found.Rows, found.Texts, query.Take, ct).ConfigureAwait(false);
        if (filled.IsFailure) return filled.ToNewResult<ConfigurationPage<TDomain>>();

        var read = filled.Value!;

        DefaultConfigurationProviderLog.DomainPageRead(
            _logger, typeof(TDomain).Name, query.Skip, query.Take, Math.Min(read.Count, query.Take),
            total.Value is { } counted ? counted.ToString(CultureInfo.InvariantCulture) : "not asked");
        return GenericResult<ConfigurationPage<TDomain>>.Success(new ConfigurationPage<TDomain>(
            query.Skip, query.Take, read.Count > query.Take, _ => read.Take(query.Take).ToAsyncEnumerable(), total.Value));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// One query answers it: the domain table filtered by <c>Id IN (...)</c>, read as the caller, so a member
    /// row-level security hides is absent from the answer rather than an error. No implementation is read.
    /// </remarks>
    public async Task<IGenericResult<IReadOnlyList<TDomain>>> Get(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
            return GenericResult<IReadOnlyList<TDomain>>.Success(Array.Empty<TDomain>());
        if (wanted.Count > _gatewayProvider.KeyChunkSize)
            return GenericResult<IReadOnlyList<TDomain>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TDomain).Name, nameof(ids), wanted.Count));

        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(DomainConfiguration.Id),
                Operator = FilterOperators.ByName("In"),
                Value = wanted.Cast<object?>().ToList(),
            },
        };
        var page = await Get(new DomainQuery(filter, null, 0, wanted.Count, false, null), ct).ConfigureAwait(false);
        if (!page.IsSuccess) return page.ToNewResult<IReadOnlyList<TDomain>>();

        var found = await page.Value!.Items.ToListAsync(ct).ConfigureAwait(false);
        return page.Value.Outcome.IsFailure
            ? page.Value.Outcome.ToNewResult<IReadOnlyList<TDomain>>()
            : GenericResult<IReadOnlyList<TDomain>>.Success(found);
    }

    // How many members the query selects in all, or nothing when the caller did not ask for a count.
    private async Task<IGenericResult<int?>> Total(IConfigurationGateway gateway, DomainQuery query, CancellationToken ct)
    {
        if (!query.IncludeTotal)
            return GenericResult<int?>.Success(null);

        var counted = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            _commands.Count(DataStoreName, PathName, query, gateway.SystemContextTenant), Target, ct).ConfigureAwait(false);
        if (!counted.IsSuccess) return counted.ToNewResult<int?>();

        return counted.Value?.FirstOrDefault() is { } row
               && row.TryGetValue(ConfigurationCommandBase<TDomain>.CountColumn, out var number)
               && number is IConvertible convertible
            ? GenericResult<int?>.Success(convertible.ToInt32(CultureInfo.InvariantCulture))
            : GenericResult<int?>.Failure(DefaultConfigurationProviderLog.CountReturnedNoResult(_logger, _commands.TableName));
    }

    // The fields the container declares as its own keys, which complete a caller's ordering.
    private IGenericResult<IReadOnlyList<string>> KeyFields()
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<IReadOnlyList<string>>();

        var path = gateway.Value!.DataStores
            .FirstOrDefault(store => string.Equals(store.Name, DataStoreName, StringComparison.Ordinal))?
            .Path(PathName);
        if (path is null || !path.IsSuccess || path.Value is null)
            return GenericResult<IReadOnlyList<string>>.Failure(
                DefaultConfigurationProviderLog.ContainerNotFoundInStore(_logger, typeof(TDomain).Name, _commands.TableName, DataStoreName));

        var container = path.Value.Container(_commands.TableName);
        if (!container.IsSuccess || container.Value is null)
            return GenericResult<IReadOnlyList<string>>.Failure(
                DefaultConfigurationProviderLog.ContainerNotFoundInStore(_logger, typeof(TDomain).Name, _commands.TableName, DataStoreName));

        var fields = new List<string>();
        foreach (var key in container.Value.Keys)
        {
            // A key that references another container is a foreign key, which says nothing of this row's identity.
            if (key.ReferencedContainer is not null) continue;
            foreach (var keyField in key.KeyFields)
            {
                if (!fields.Contains(keyField.LocalField.Name, StringComparer.Ordinal))
                    fields.Add(keyField.LocalField.Name);
            }
        }

        return fields.Count == 0
            ? GenericResult<IReadOnlyList<string>>.Failure(
                DefaultConfigurationProviderLog.ContainerKeyNotDeclared(_logger, _commands.TableName, "Physical"))
            : GenericResult<IReadOnlyList<string>>.Success(fields);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A member that does not exist is a failure here, not an empty collection: an empty list would say
    /// the member has none, about a member that is not there. A provider that fills its children from another domain is handed them once (FDW-6777).
    /// </remarks>
    public async Task<IGenericResult<IReadOnlyList<TChild>>> Get<TChild>(string name, int levels, CancellationToken ct = default)
    {
        var provider = await MemberProvider(name, ct).ConfigureAwait(false);
        if (provider.IsFailure) return provider.ToNewResult<IReadOnlyList<TChild>>();

        var (member, implementation) = provider.Value;
        var children = await implementation.Get<TImplementationConfiguration, TChild>(member.Id, levels, ct).ConfigureAwait(false);
        return await FillChildren(member.Id, children, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The owner is identified by its id alone; the member's name selects the implementation that
    /// reads it. A member that does not exist is a failure, as it is for the member's own collections. A provider that fills its children from another
    /// domain is handed them once, with the Id of the member they hang from, whose descriptions own theirs (FDW-6777).
    /// </remarks>
    public async Task<IGenericResult<IReadOnlyList<TChild>>> Get<TOwner, TChild>(string name, Guid ownerId, int levels, CancellationToken ct = default)
    {
        var provider = await MemberProvider(name, ct).ConfigureAwait(false);
        if (provider.IsFailure) return provider.ToNewResult<IReadOnlyList<TChild>>();

        var children = await provider.Value.Implementation.Get<TOwner, TChild>(ownerId, levels, ct).ConfigureAwait(false);
        return await FillChildren(provider.Value.Member.Id, children, ct).ConfigureAwait(false);
    }

    // The children of a child read, handed once to a provider that fills them from another domain (FDW-6777). A failed read, a read that found none and a
    // provider that fills nothing answer as they were read.
    private async Task<IGenericResult<IReadOnlyList<TChild>>> FillChildren<TChild>(Guid memberId, IGenericResult<IReadOnlyList<TChild>> children, CancellationToken ct)
    {
        if (children.IsFailure || children.Value is not { Count: > 0 } read || this is not IConfigurationChildReadObserver<TImplementationConfiguration> observer)
            return children;

        var filled = await observer.ReadChildren(memberId, read, ct).ConfigureAwait(false);
        return filled.IsFailure ? filled.ToNewResult<IReadOnlyList<TChild>>() : children;
    }

    // The members of one page, composed one at a time as the caller enumerates them. The first member
    // that cannot be composed ends the page and is reported through the page's outcome.
    private async IAsyncEnumerable<TImplementationConfiguration> Members(
        List<TDomain> rows,
        int levels,
        ConfigurationReadOptions options,
        IReadOnlyDictionary<Guid, string>? texts,
        Action<IGenericResult> fail,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var sets = await ReadSets(rows, levels, ct).ConfigureAwait(false);
        if (sets.IsFailure)
        {
            fail(sets);
            yield break;
        }

        // The page is composed whole and filled once (FDW-6208): a page that streamed one member at a time could not fill it with one read. The set is
        // already in memory, so holding the composed members costs no new memory.
        var members = new List<TImplementationConfiguration>(rows.Count);
        foreach (var row in rows)
        {
            var loaded = await Compose(row, _ => FromSet(sets.Value!, row), levels, null, options, ct).ConfigureAwait(false);
            if (!loaded.IsSuccess)
            {
                fail(loaded);
                yield break;
            }

            if (loaded.Value is not null) members.Add(loaded.Value);
        }

        var filled = await FillOrLeaveOut(members, null, options, texts, ct).ConfigureAwait(false);
        if (filled.IsFailure)
        {
            fail(filled);
            yield break;
        }

        foreach (var member in members) yield return member;

        DefaultConfigurationProviderLog.DomainListComposed(_logger, typeof(TImplementationConfiguration).Name, rows.Count, members.Count);
    }

    // The current domain row a command selects, or none. None is not a failure here: a read by name
    // or id answers "not configured" with an empty success, and the caller decides what that means.
    private async Task<IGenericResult<TDomain?>> DomainRow(IDataCommand command, string key, CancellationToken ct)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<TDomain?>();
        return await DomainRowOn(gateway.Value!, command, key, ct).ConfigureAwait(false);
    }

    // The current member of a name. A read by name under a system context carrying a tenant sees only that tenant's own and
    // the shared rows, as a person of the tenant does (FDW-10867); the gateway states the tenant, so the gateway is read
    // first and the command built from it.
    private async Task<IGenericResult<TDomain?>> DomainRowByName(string name, CancellationToken ct)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<TDomain?>();
        return await DomainRowOn(gateway.Value!, _commands.Find(DataStoreName, PathName, name, gateway.Value!.SystemContextTenant), name, ct).ConfigureAwait(false);
    }

    private async Task<IGenericResult<TDomain?>> DomainRowOn(IConfigurationGateway gateway, IDataCommand command, string key, CancellationToken ct)
    {
        var rows = await gateway.Execute<IEnumerable<TDomain>>(command, Target, ct).ConfigureAwait(false);
        if (!rows.IsSuccess) return rows.ToNewResult<TDomain?>();
        var single = OnlyRow(rows.Value, key);
        if (single.IsFailure || single.Value is not null) return single;

        DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, key);
        return GenericResult<TDomain?>.Success(null);
    }

    // The one current row a key selects, none, or a refusal when the caller can see more than one. A name is unique
    // within a tenant, and a caller can see several tenants' rows (shared rows from every tenant, every tenant's from
    // the global one), so the first row back is not necessarily the one asked for; acting on it would act on a
    // configuration the caller did not choose (FDW-1101).
    //
    // A write whose record carries the durable Id of the member it changes names that member (FDW-4459): an administrator writing another tenant's member writes under that
    // tenant's system scope, which sees every tenant's rows, so the name alone can match several. Only when exactly one of them has the record's Id is it the row; an Id that
    // none carries still leaves the name ambiguous and refused.
    private IGenericResult<TDomain?> OnlyRow(IEnumerable<TDomain>? rows, string key, Guid memberId = default)
    {
        // A read that answers with no row set has selected nothing, the same answer as an empty one.
        if (rows is null)
            return GenericResult<TDomain?>.Success(null);

        var found = rows.ToList();
        if (found.Count <= 1)
            return GenericResult<TDomain?>.Success(found.Count == 1 ? found[0] : null);

        if (memberId != Guid.Empty && found.Count(row => row.Id == memberId) == 1)
            return GenericResult<TDomain?>.Success(found.Single(row => row.Id == memberId));

        return GenericResult<TDomain?>.Failure(
            ServicesResultCodes.ByName("ConfigurationNameAmbiguous"), _logger,
            ResultDetails.Create("type", typeof(TImplementationConfiguration).Name, "name", key, "count", found.Count)
                .With("ids", string.Join(", ", found.Take(MaxAmbiguousIds).Select(Shown))));
    }

    // A member in the refusal of a text that finds several: its id, with its name and tenant where the record holds the tenant, so the caller can tell them apart.
    private static string Shown(TDomain row)
        => row is ITenantOwnedDomainConfiguration owned
            ? string.Create(CultureInfo.InvariantCulture, $"{row.Id:D} '{row.Name}' of tenant {owned.TenantId:D}")
            : row.Id.ToString("D", CultureInfo.InvariantCulture);

    // The named member's domain row and the implementation provider it names, for a read of part of
    // the member. Unlike a read of the whole member, the member must exist.
    private async Task<IGenericResult<(TDomain Member, IImplementationConfigurationProvider<TImplementationConfiguration> Implementation)>> MemberProvider(
        string name, CancellationToken ct)
    {
        var row = await DomainRowByName(name, ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<(TDomain, IImplementationConfigurationProvider<TImplementationConfiguration>)>();
        if (row.Value is not { } member)
            return GenericResult<(TDomain, IImplementationConfigurationProvider<TImplementationConfiguration>)>.Failure(
                DefaultConfigurationProviderLog.ConfigurationNotFound(_logger, typeof(TImplementationConfiguration).Name, name));

        var provider = Provider(member);
        return provider.IsFailure
            ? provider.ToNewResult<(TDomain, IImplementationConfigurationProvider<TImplementationConfiguration>)>()
            : GenericResult<(TDomain, IImplementationConfigurationProvider<TImplementationConfiguration>)>.Success((member, provider.Value!));
    }

    private IGenericResult<IImplementationConfigurationProvider<TImplementationConfiguration>> Provider(TDomain row)
        => row.Implementation is { } implementation && _implementations.TryGetValue(implementation, out var provider)
            ? GenericResult<IImplementationConfigurationProvider<TImplementationConfiguration>>.Success(provider)
            : Unattached(row.Name, row.Implementation).ToNewResult<IImplementationConfigurationProvider<TImplementationConfiguration>>();

    // The implementations of a list of domain rows, read a set to the implementation provider the rows name and not a row at a time: a
    // statement for each table at each level, whatever the number of rows (FDW-3906). A row whose implementation has no provider fails the
    // read, as it fails a read of the row alone.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, TImplementationConfiguration>>> ReadSets(
        IReadOnlyList<TDomain> rows, int levels, CancellationToken ct)
    {
        var found = new Dictionary<Guid, TImplementationConfiguration>();
        foreach (var group in rows.GroupBy(row => row.Implementation ?? string.Empty, StringComparer.Ordinal))
        {
            var provider = Provider(group.First());
            if (provider.IsFailure)
                return provider.ToNewResult<IReadOnlyDictionary<Guid, TImplementationConfiguration>>();

            var set = await provider.Value!.GetSet(group.Select(row => row.Id), levels, ct).ConfigureAwait(false);
            if (set.IsFailure)
                return set.ToNewResult<IReadOnlyDictionary<Guid, TImplementationConfiguration>>();

            foreach (var pair in set.Value!)
                found[pair.Key] = pair.Value;
        }

        return GenericResult<IReadOnlyDictionary<Guid, TImplementationConfiguration>>.Success(found);
    }

    // What a single-row read answers for a row with no current implementation: success with nothing, which the list loops skip.
    private static Task<IGenericResult<TImplementationConfiguration>> FromSet(
        IReadOnlyDictionary<Guid, TImplementationConfiguration> set, TDomain row)
        => Task.FromResult<IGenericResult<TImplementationConfiguration>>(
            GenericResult<TImplementationConfiguration>.Success(set.GetValueOrDefault(row.Id)!));

    // A single member read: composed, then filled when this provider declares it fills from another domain (FDW-6208). A past instant is refused for
    // such a provider, because what it fills has no as-of read.
    private async Task<IGenericResult<TImplementationConfiguration>> ComposeOne(
        TDomain row,
        Func<IImplementationConfigurationProvider<TImplementationConfiguration>, Task<IGenericResult<TImplementationConfiguration>>> read,
        int levels,
        DateTimeOffset? asOf,
        ConfigurationReadOptions options,
        CancellationToken ct)
    {
        if (asOf is not null && (this is IConfigurationReadObserver<TImplementationConfiguration> || this is IConfigurationOwnText<TImplementationConfiguration>))
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.ReadObserverAsOfNotSupported(_logger, typeof(TImplementationConfiguration).Name, row.Name));

        var loaded = await Compose(row, read, levels, asOf, options, ct).ConfigureAwait(false);
        if (!loaded.IsSuccess) return loaded;
        if (loaded.Value is null) return loaded;

        var filled = await FillOrLeaveOut([loaded.Value], asOf, options, null, ct).ConfigureAwait(false);
        return filled.IsFailure ? filled.ToNewResult<TImplementationConfiguration>() : loaded;
    }

    // The one rule of the read options (FDW-7326): a read that states it leaves the fill out runs no fill observer of any kind for the members it hands out, and reads
    // no description of theirs. The members of the other reads that state no options are filled as they always were. The texts are those the read joined, if it did.
    private Task<IGenericResult> FillOrLeaveOut(
        List<TImplementationConfiguration> members, DateTimeOffset? asOf, ConfigurationReadOptions options, IReadOnlyDictionary<Guid, string>? texts, CancellationToken ct)
    {
        if (options.FillsMembers) return FillSet(members, asOf, texts, ct);

        if (this is not IConfigurationReadObserver<TImplementationConfiguration> && this is not IConfigurationOwnText<TImplementationConfiguration>)
            return Task.FromResult(GenericResult.Success());

        // Only a provider that fills has a member the read left empty; a record of any other provider reads the same either way and saves as it always did.
        foreach (var member in members) _readWithoutFill.AddOrUpdate(member, member);
        DefaultConfigurationProviderLog.FillLeftOut(_logger, typeof(TImplementationConfiguration).Name, members.Count);
        return Task.FromResult(GenericResult.Success());
    }

    // The members of one read, given their own descriptions (joined with their rows, or read for them) and then filled once by the provider that declares it fills
    // them from another domain (FDW-6208).
    private async Task<IGenericResult> FillSet(
        List<TImplementationConfiguration> members, DateTimeOffset? asOf, IReadOnlyDictionary<Guid, string>? texts, CancellationToken ct)
    {
        if (members.Count == 0)
            return GenericResult.Success();

        if (this is IConfigurationOwnText<TImplementationConfiguration> own)
        {
            if (texts is null)
            {
                var read = await own.Descriptions.OwnTexts(own.DescriptionType, [.. members.Select(member => member.Id)], ct).ConfigureAwait(false);
                if (read.IsFailure || read.Value is null) return read;
                texts = read.Value;
            }

            GiveTexts(own, members, member => member.Id, texts);
        }

        return this is IConfigurationReadObserver<TImplementationConfiguration> observer
            ? await observer.Read(members, asOf, ct).ConfigureAwait(false)
            : GenericResult.Success();
    }

    private static void GiveTexts<TRecord>(
        IConfigurationOwnText<TRecord> own, IEnumerable<TRecord> records, Func<TRecord, Guid> idOf, IReadOnlyDictionary<Guid, string> texts)
    {
        foreach (var record in records)
        {
            if (texts.TryGetValue(idOf(record), out var text)) own.SetOwnText(record, text);
        }
    }

    // Whether a composed list read joins each thing's own description to its row: it fills members and the provider declares the implementation record takes it.
    private bool JoinsComposedText(ConfigurationReadOptions options)
        => options.FillsMembers && this is IConfigurationOwnText<TImplementationConfiguration>;

    // The domain rows a command selects, with each thing's own description joined to its row when the read asks for it. A paged read states its page's size:
    // the row it reads past the page gets no description, so nothing wrong with the next page's text fails this one.
    private async Task<IGenericResult<ConfigurationRowsWithText<TDomain>>> ListRows(
        IConfigurationGateway gateway, IDataCommand command, bool joinsText, int? pageSize, CancellationToken ct)
    {
        if (joinsText && this is IConfigurationListSearch declared)
        {
            var join = await declared.Descriptions.OwnText(declared.DescriptionType, nameof(DomainConfiguration.Id), ct).ConfigureAwait(false);
            return join.IsFailure || join.Value is not { } ownText
                ? join.ToNewResult<ConfigurationRowsWithText<TDomain>>()
                : await ConfigurationOwnTextRows.Read<TDomain>(gateway, _commands.Joined(command, ownText), Target, declared, ownText, pageSize, _logger, ct).ConfigureAwait(false);
        }

        var rows = await gateway.Execute<IEnumerable<TDomain>>(command, Target, ct).ConfigureAwait(false);
        return rows.IsSuccess
            ? GenericResult<ConfigurationRowsWithText<TDomain>>.Success(new ConfigurationRowsWithText<TDomain>(rows.Value?.ToList(), null))
            : rows.ToNewResult<ConfigurationRowsWithText<TDomain>>();
    }

    // Reads a domain row's implementation through the provider the row names, then stamps the row's
    // identity onto it.
    private async Task<IGenericResult<TImplementationConfiguration>> Compose(
        TDomain row,
        Func<IImplementationConfigurationProvider<TImplementationConfiguration>, Task<IGenericResult<TImplementationConfiguration>>> read,
        int levels,
        DateTimeOffset? asOf,
        ConfigurationReadOptions options,
        CancellationToken ct,
        bool attachTrees = true)
    {
        var provider = Provider(row);
        if (provider.IsFailure) return provider.ToNewResult<TImplementationConfiguration>();

        var loaded = await read(provider.Value!).ConfigureAwait(false);
        if (loaded is { IsSuccess: true, Value: not null })
        {
            // Id with the other three: Save stamps the domain row's Id onto the implementation, and
            // every foreign key that names a member -- UserRole.UserId, RolePermission.RoleId -- holds
            // that domain Id. Leaving the implementation row's own Id here made a read disagree with
            // the write and with every reference to the member, so a user resolved for login was
            // verified, tenanted and made a principal under an Id nothing else knew.
            loaded.Value.Id = row.Id;
            loaded.Value.Name = row.Name;
            loaded.Value.Domain = row.Domain;
            loaded.Value.Implementation = row.Implementation!;

            // The list fields are read from the domain row, not the implementation: the
            // implementation's table no longer holds them, so nothing else would set them.
            var stamped = StampListFields(row, loaded.Value);
            if (stamped.IsFailure) return stamped.ToNewResult<TImplementationConfiguration>();

            // The members of a tree are members of this domain, so they can only be hung once this one's identity is stamped.
            if (attachTrees)
            {
                var hung = await AttachTrees(loaded.Value, levels, asOf, options, ct).ConfigureAwait(false);
                if (hung.IsFailure) return hung.ToNewResult<TImplementationConfiguration>();
            }

            // Why the level is checked here (FDW-10483): the log method builds the message it returns at every level, and nothing takes this one.
            if (_logger.IsEnabled(LogLevel.Trace))
            {
                DefaultConfigurationProviderLog.DomainRowComposed(
                    _logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id, row.Implementation!);
            }
        }

        return loaded;
    }

    // A record that holds a list of its own type is a tree (see ConfigurationTrees): its members are the other members of this
    // domain whose parent link names it. Every member is composed once, flat, and hung in memory.
    private async Task<IGenericResult> AttachTrees(TImplementationConfiguration root, int levels, DateTimeOffset? asOf, ConfigurationReadOptions options, CancellationToken ct)
    {
        // A record with no generated mapper declares no child lists, so it holds no tree.
        var recordType = root.GetType();
        var mapper = PocoMapperCollection.ByName(recordType.Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult.Success();

        var trees = mapper.CascadeChildren.Where(d => ConfigurationTrees.IsTree(d, recordType)).ToList();
        if (trees.Count == 0 || levels <= 0)
            return GenericResult.Success();

        if (asOf is not null)
            return GenericResult.Failure(DefaultConfigurationProviderLog.TreeAsOfNotSupported(_logger, recordType.Name, root.Name));

        var link = TreeLink(root);
        if (link.IsFailure) return link;

        var members = await ComposeMembers(levels - 1, options, ct).ConfigureAwait(false);
        if (members.IsFailure) return members;

        return ConfigurationTrees.Attach(root, members.Value!, link.Value!, trees, mapper, levels, _logger);
    }

    /// <summary>
    /// Reads every member of the domain composed to the given levels but not hung into trees, in a fixed number of statements (FDW-4449).
    /// </summary>
    /// <remarks>
    /// <see cref="Get(int, CancellationToken)"/> hangs a tree domain's members into trees, which re-reads the domain once for each member, so a list of N members
    /// costs a number of statements that grows with N. This reads the domain's rows once, their implementation rows once and each child collection once, and leaves the
    /// members flat: the caller rebuilds whatever tree it needs from the parent link in memory. The rows are those the caller may see, as for every read here.
    /// </remarks>
    /// <param name="levels">How many levels of child collections to read: <see cref="ConfigurationLevels.RecordOnly"/> for the rows alone, <see cref="ConfigurationLevels.Children"/> for each member's own child collections.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every member, flat, or the failure of the read.</returns>
    public Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> GetFlat(int levels, CancellationToken ct = default)
        => GetFlat(levels, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> GetFlat(int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var members = await ComposeMembers(levels, options, ct).ConfigureAwait(false);
        return members.IsFailure
            ? members.ToNewResult<IReadOnlyList<TImplementationConfiguration>>()
            : GenericResult<IReadOnlyList<TImplementationConfiguration>>.Success([.. members.Value!.OfType<TImplementationConfiguration>()]);
    }

    // Every member of the domain, composed to the given levels but not hung into trees.
    private async Task<IGenericResult<IReadOnlyList<IImplementationConfiguration>>> ComposeMembers(int levels, ConfigurationReadOptions options, CancellationToken ct)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<IReadOnlyList<IImplementationConfiguration>>();

        var rows = await gateway.Value!.Execute<IEnumerable<TDomain>>(
            _commands.List(DataStoreName, PathName), Target, ct).ConfigureAwait(false);
        if (!rows.IsSuccess) return rows.ToNewResult<IReadOnlyList<IImplementationConfiguration>>();

        var members = new List<IImplementationConfiguration>();
        if (rows.Value is null)
            return GenericResult<IReadOnlyList<IImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.DomainListReturnedNoResult(_logger, typeof(TImplementationConfiguration).Name));

        var sets = await ReadSets([.. rows.Value], levels, ct).ConfigureAwait(false);
        if (sets.IsFailure) return sets.ToNewResult<IReadOnlyList<IImplementationConfiguration>>();

        var composed = new List<TImplementationConfiguration>();
        foreach (var row in rows.Value)
        {
            var loaded = await Compose(row, _ => FromSet(sets.Value!, row), levels, null, options, ct, attachTrees: false).ConfigureAwait(false);
            if (!loaded.IsSuccess) return loaded.ToNewResult<IReadOnlyList<IImplementationConfiguration>>();
            if (loaded.Value is not null) composed.Add(loaded.Value);
        }

        var filled = await FillOrLeaveOut(composed, null, options, null, ct).ConfigureAwait(false);
        if (filled.IsFailure) return filled.ToNewResult<IReadOnlyList<IImplementationConfiguration>>();

        foreach (var member in composed) members.Add(member);
        return GenericResult<IReadOnlyList<IImplementationConfiguration>>.Success(members);
    }

    // The field a member's parent is named in: the one Foreign key from its implementation container to this domain's durable Id.
    private IGenericResult<string> TreeLink(TImplementationConfiguration root)
    {
        if (!_implementations.TryGetValue(root.Implementation, out var provider))
            return Unattached(root.Name, root.Implementation).ToNewResult<string>();

        var links = LinksToDomain(provider.ContainerName);
        if (links.IsFailure) return links.ToNewResult<string>();

        return links.Value!.Count switch
        {
            0 => GenericResult<string>.Failure(DefaultConfigurationProviderLog.TreeLinkNotDeclared(_logger, root.GetType().Name, provider.ContainerName)),
            1 => GenericResult<string>.Success(links.Value[0]),
            _ => GenericResult<string>.Failure(DefaultConfigurationProviderLog.TreeLinkAmbiguous(_logger, root.GetType().Name, provider.ContainerName, links.Value.Count)),
        };
    }

    // The fields of an implementation container that are Foreign keys to this domain's durable Id, read from the store's configuration.
    private IGenericResult<List<string>> LinksToDomain(string implementationContainer)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<List<string>>();

        var path = gateway.Value!.DataStores
            .FirstOrDefault(store => string.Equals(store.Name, DataStoreName, StringComparison.Ordinal))?
            .Path(PathName);
        var domain = path is { IsSuccess: true, Value: not null } ? path.Value.Container(_commands.TableName) : null;
        if (domain is null || domain.IsFailure || domain.Value is null)
            return GenericResult<List<string>>.Failure(
                DefaultConfigurationProviderLog.ContainerNotFoundInStore(_logger, typeof(TDomain).Name, _commands.TableName, DataStoreName));

        var logical = ConfigurationKeys.FieldOf(domain.Value.Keys, "Logical");
        if (logical is null)
            return GenericResult<List<string>>.Failure(
                DefaultConfigurationProviderLog.NoSuitableKeyForContainer(_logger, typeof(TImplementationConfiguration).Name, domain.Value.Name));

        var referencing = domain.Value.ReferencingKeys;
        if (referencing.IsFailure) return referencing.ToNewResult<List<string>>();

        return GenericResult<List<string>>.Success(referencing.Value!
            .Where(b => string.Equals(b.Owner.Name, implementationContainer, StringComparison.Ordinal)
                        && b.Key.KeyFields.Count == 1
                        && string.Equals(b.Key.KeyFields[0].ReferencedField?.Name, logical, StringComparison.Ordinal))
            .Select(b => b.Key.KeyFields[0].LocalField.Name)
            .ToList());
    }

    /// <summary>The record's properties beyond the four every domain has, in the order its mapper declares them.</summary>
    /// <remarks>
    /// Found by comparing the record's mapper with <see cref="DomainConfiguration"/>'s, so what a domain
    /// lists is whatever its record declares -- no name is written here. A domain that keeps the plain
    /// record has none, and every use of this is then a no-op.
    /// </remarks>
    private IGenericResult<IReadOnlyList<string>> ListFields()
    {
        if (_listFields is { } known)
            return GenericResult<IReadOnlyList<string>>.Success(known);

        var record = PocoMapperCollection.ByName(typeof(TDomain).Name);
        if (record == PocoMapperCollection.NotFound)
            return GenericResult<IReadOnlyList<string>>.Failure(
                DefaultConfigurationProviderLog.DetachMapperMissing(_logger, typeof(TDomain).Name));

        var plain = PocoMapperCollection.ByName(nameof(DomainConfiguration));
        if (plain == PocoMapperCollection.NotFound)
            return GenericResult<IReadOnlyList<string>>.Failure(
                DefaultConfigurationProviderLog.DetachMapperMissing(_logger, nameof(DomainConfiguration)));

        _listFields = record.GetPropertyNames().Where(name => !plain.GetPropertyNames().Contains(name, StringComparer.Ordinal)).ToList();
        return GenericResult<IReadOnlyList<string>>.Success(_listFields);
    }

    // The rows of a domain page, copied and then filled by the observer the provider declares. The rows are the gateway cache's, shared by every caller of the same query: the fill
    // writes into the copies, never into them (FDW-7326).
    private async Task<IGenericResult<List<TDomain>>> FilledDomainPage(
        IEnumerable<TDomain> rows, IReadOnlyDictionary<Guid, string>? texts, int take, CancellationToken ct)
    {
        var copied = CopyDomainRows(rows);
        if (copied.IsFailure) return copied;
        if (texts is not null && this is IConfigurationOwnText<TDomain> own)
            GiveTexts(own, copied.Value!, record => record.Id, texts);
        if (this is not IConfigurationDomainReadObserver<TDomain> observer || copied.Value!.Count == 0)
            return copied;

        var filled = await observer.Read(copied.Value.Take(take).ToList(), ct).ConfigureAwait(false);
        return filled.IsFailure ? filled.ToNewResult<List<TDomain>>() : copied;
    }

    // The domain rows of a page, each copied through the row mapper (the way the implementation provider detaches the rows it reads): a record the gateway cached is the cache's,
    // and the page's fill writes the description onto the rows it returns.
    private IGenericResult<List<TDomain>> CopyDomainRows(IEnumerable<TDomain> rows)
    {
        var mapper = PocoMapperCollection.ByName(typeof(TDomain).Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult<List<TDomain>>.Failure(DefaultConfigurationProviderLog.DetachMapperMissing(_logger, typeof(TDomain).Name));

        var copies = new List<TDomain>();
        foreach (var row in rows)
        {
            var copy = new TDomain();
            foreach (var parameter in mapper.MapToParameters(row))
            {
                // A property the mapper cannot set (init-only) is a failure, never a value left off the copy (FDW-8590).
                var set = mapper.SetValue(copy, parameter.Key, parameter.Value);
                if (set.IsFailure) return set.ToNewResult<List<TDomain>>();
            }

            copies.Add(copy);
        }

        return GenericResult<List<TDomain>>.Success(copies);
    }

    /// <summary>Copies the domain row's list fields onto the implementation a read composed.</summary>
    private IGenericResult StampListFields(TDomain row, TImplementationConfiguration implementation)
    {
        var fields = ListFields();
        if (fields.IsFailure) return fields;
        if (fields.Value!.Count == 0) return GenericResult.Success();

        var mapper = PocoMapperCollection.ByName(implementation.GetType().Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult.Failure(DefaultConfigurationProviderLog.DetachMapperMissing(_logger, implementation.GetType().Name));

        var values = PocoMapperCollection.ByName(typeof(TDomain).Name).MapToParameters(row);
        foreach (var field in fields.Value)
        {
            if (!mapper.GetPropertyNames().Contains(field, StringComparer.Ordinal))
                return GenericResult.Failure(DefaultConfigurationProviderLog.ListFieldNotOnImplementation(
                    _logger, typeof(TDomain).Name, implementation.GetType().Name, field));

            // An init-only list field is refused, not skipped (FDW-8590): the record would read without a value the domain row holds.
            var set = mapper.SetValue(implementation, field, values[field]);
            if (set.IsFailure) return set;
        }

        return GenericResult.Success();
    }

    /// <summary>Copies the implementation's list fields onto the domain record a save is about to write.</summary>
    private IGenericResult TakeListFields(TImplementationConfiguration implementation, TDomain row)
    {
        var fields = ListFields();
        if (fields.IsFailure) return fields;
        if (fields.Value!.Count == 0) return GenericResult.Success();

        var mapper = PocoMapperCollection.ByName(implementation.GetType().Name);
        if (mapper == PocoMapperCollection.NotFound)
            return GenericResult.Failure(DefaultConfigurationProviderLog.DetachMapperMissing(_logger, implementation.GetType().Name));

        var values = mapper.MapToParameters(implementation);
        foreach (var field in fields.Value)
        {
            if (!values.TryGetValue(field, out var value))
                return GenericResult.Failure(DefaultConfigurationProviderLog.ListFieldNotOnImplementation(
                    _logger, typeof(TDomain).Name, implementation.GetType().Name, field));

            if (value is null && row is ITenantOwnedDomainConfiguration && string.Equals(field, nameof(ITenantOwnedDomainConfiguration.TenantId), StringComparison.Ordinal))
                return GenericResult.Failure(DefaultConfigurationProviderLog.TenantNotStated(_logger, implementation.GetType().Name, implementation.Name));

            // An init-only list field is refused, not skipped (FDW-8590): a save would write the domain row without the value the record holds.
            var set = PocoMapperCollection.ByName(typeof(TDomain).Name).SetValue(row, field, value);
            if (set.IsFailure) return set;
        }

        return GenericResult.Success();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// FDW-811 REVERT (2026-09-18): this used to batch domain rows by Implementation and dispatch one
    /// <c>Get(IEnumerable&lt;Guid&gt;)</c> call per implementation, matching each returned item back to
    /// its domain row via a dictionary keyed by <c>item.Id</c>. That key is the *implementation* row's
    /// own Id -- a different Guid from the domain row's Id by design (the domain/implementation split:
    /// the implementation only gets the domain's Id stamped onto it AFTER a successful match). Looking
    /// that dictionary up by <c>domainRow.Id</c> can therefore never match, for any domain using this
    /// method, regardless of connection type. Confirmed live: "Composed 0 of 2
    /// IAuthenticationFlowImplementationConfiguration row(s)" despite both individual implementation
    /// reads succeeding (each logged its own "Composed AuthenticationFlowImplementationConfiguration
    /// for domain id ..." immediately before) -- the aggregation step silently discarded both.
    /// Reverted to the pre-FDW-811 per-row loop below: one single-id
    /// <c>IImplementationConfigurationProvider{TImplementationConfiguration}.Get(Guid, CancellationToken)</c>
    /// call per domain row, with no dictionary/Guid-matching step to get wrong. See FDW-811.
    /// </remarks>
    public Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> Get(CancellationToken ct = default)
        => Get(ConfigurationLevels.WholeAggregate, ct);

    /// <inheritdoc/>
    public Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> Get(int levels, CancellationToken ct = default)
        => Get(levels, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> Get(int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        var rows = await ListRows(gateway.Value!, _commands.List(DataStoreName, PathName), JoinsComposedText(options), null, ct).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } found) return rows.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        return await ComposeSet(found.Rows ?? [], levels, options, found.Texts, ct).ConfigureAwait(false);
    }

    /// <summary>Reads the members with these Ids, composed, in a statement for each table at each level for each key chunk of them (FDW-8015).</summary>
    /// <param name="ids">The members' durable Ids, any number: they are read the gateway's key chunk at a time.</param>
    /// <param name="levels">How many levels of children to read.</param>
    /// <param name="options">Whether the members another domain supplies are filled.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The members found, read as the caller: one row-level security hides, or that is not there, is absent from the answer.</returns>
    public async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> Get(
        IReadOnlyCollection<Guid> ids, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var found = new List<TImplementationConfiguration>();
        List<IGenericMessage> leftOut = [];
        foreach (var chunk in ids.Distinct().Chunk(_gatewayProvider.KeyChunkSize))
        {
            var rows = await Get(chunk, ct).ConfigureAwait(false);
            if (rows.IsFailure) return rows.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

            var composed = await ComposeSet(rows.Value ?? [], levels, options, null, ct).ConfigureAwait(false);
            if (composed.IsFailure) return composed;

            found.AddRange(composed.Value ?? []);
            leftOut.AddRange(composed.Messages);
        }

        return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Success(found, leftOut);
    }

    // The members of a list of domain rows: their implementations read a set at a time, each composed with its row, then filled as the read states.
    private async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> ComposeSet(
        IReadOnlyList<TDomain> rows, int levels, ConfigurationReadOptions options, IReadOnlyDictionary<Guid, string>? texts, CancellationToken ct)
    {
        var (attached, leftOut) = LeaveOutUnattached(rows);
        var sets = await ReadSets(attached, levels, ct).ConfigureAwait(false);
        if (sets.IsFailure) return sets.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        var found = new List<TImplementationConfiguration>();
        foreach (var row in attached)
        {
            var loaded = await Compose(row, _ => FromSet(sets.Value!, row), levels, null, options, ct).ConfigureAwait(false);
            if (!loaded.IsSuccess) return loaded.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();
            if (loaded.Value is null) continue;
            found.Add(loaded.Value);
        }

        var filled = await FillOrLeaveOut(found, null, options, texts, ct).ConfigureAwait(false);
        if (filled.IsFailure) return filled.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        // The rows left out travel with the members, each with its refusal, so a caller sees them and nothing is dropped silently (FDW-8360).
        return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Success(found, leftOut);
    }

    // The one rule of a member a list cannot compose (FDW-8360): the list states it, with its code, in its answer; only whether the read goes on for the rest differs.
    // A member with no implementation row fails the page that would show it (SERVICES-91006, FDW-8294). A member whose implementation nothing is attached under fails
    // the read (SERVICES-61006, FDW-3906) unless the domain declares IConfigurationListLeavesOutUnattached; then the read goes on with the rows returned here, and
    // each row left out is carried on the success as a LeftOutListMemberMessage.
    private (List<TDomain> Attached, List<IGenericMessage> LeftOut) LeaveOutUnattached(IEnumerable<TDomain> rows)
    {
        if (this is not IConfigurationListLeavesOutUnattached) return ([.. rows], []);

        List<TDomain> attached = [];
        List<IGenericMessage> leftOut = [];
        foreach (var row in rows)
        {
            var provider = Provider(row);
            if (provider.IsFailure)
            {
                var reason = provider.FailureReason();
                leftOut.Add(new LeftOutListMemberMessage(new LeftOutListMember
                {
                    Name = row.Name,
                    Implementation = row.Implementation ?? string.Empty,
                    Code = reason.Code,
                    Message = reason.Message,
                }));
                continue;
            }

            attached.Add(row);
        }

        return (attached, leftOut);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<T>>> Find<T>(Func<T, bool> predicate, CancellationToken ct = default)
        where T : TImplementationConfiguration
    {
        var all = await Get(ct).ConfigureAwait(false);
        if (!all.IsSuccess) return all.ToNewResult<IReadOnlyList<T>>();

        var matched = new List<T>();
        foreach (var one in all.Value ?? [])
        {
            if (one is T typed && predicate(typed)) matched.Add(typed);
        }

        // The members the list answered without go on with the ones found (FDW-8360).
        return GenericResult<IReadOnlyList<T>>.Success(matched, all.Messages);
    }

    /// <inheritdoc/>
    public Task<IGenericResult> Save<T>(
        T implementationConfiguration, string domain, string implementationName, string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration
        => WriteInOwnUnit(implementationConfiguration, domain, implementationName, name, mayCreate: true, mayReplace: true, null, ct);

    /// <inheritdoc/>
    public Task<IGenericResult> Update<T>(
        T implementationConfiguration, string domain, string implementationName, string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration
        => WriteInOwnUnit(implementationConfiguration, domain, implementationName, name, mayCreate: false, mayReplace: true, null, ct);

    /// <inheritdoc/>
    public Task<IGenericResult> Create<T>(
        T implementationConfiguration, string domain, string implementationName, string name,
        CancellationToken ct = default)
        where T : TImplementationConfiguration
        => WriteInOwnUnit(implementationConfiguration, domain, implementationName, name, mayCreate: true, mayReplace: false, null, ct);

    // A record read without the members another domain supplies is for reading (FDW-7326): its empty member is "not read", and the write observer would take it for "cleared"
    // and remove the stored text. The refusal comes before any write and before an observer runs, and says what to do.
    private IGenericResult RefuseReadWithoutFill(TImplementationConfiguration implementationConfiguration)
        => _readWithoutFill.TryGetValue(implementationConfiguration, out _)
            ? GenericResult.Failure(DefaultConfigurationProviderLog.RecordReadWithoutFillNotSaved(
                _logger, typeof(TImplementationConfiguration).Name, implementationConfiguration.Name))
            : GenericResult.Success();

    // Whether the provider's gate lets the caller write this member (FDW-8232); a provider that declares no gate admits every write.
    private IGenericResult Admitted(TImplementationConfiguration implementationConfiguration)
        => this is IConfigurationWriteGate<TImplementationConfiguration> gate ? gate.Admits(implementationConfiguration) : GenericResult.Success();

    // Whether the provider's gate lets the caller remove this member (FDW-8232); a provider that declares no gate admits every removal.
    // Asked of the stored row's name: an id names no setting, so a rule keyed by name is never judged on the id's text (FDW-9293).
    private IGenericResult AdmittedRemoval(Guid id, string name)
        => this is IConfigurationWriteGate<TImplementationConfiguration> gate ? gate.AdmitsRemoval(id, name) : GenericResult.Success();

    // Whether the provider's gate lets the member take the name (FDW-10801); a provider that declares no gate admits every name.
    private Task<IGenericResult> AdmittedRename(Guid id, string storedName, string newName, CancellationToken ct)
        => this is IConfigurationRenameGate gate && !string.Equals(storedName, newName, StringComparison.Ordinal)
            ? gate.AdmitsRename(id, storedName, newName, ct)
            : Task.FromResult(GenericResult.Success());

    // The write of a unit the caller opened: refused first when the record was read without the members another domain supplies.
    private Task<IGenericResult> WriteWhole<T>(
        T implementationConfiguration, string domain, string implementationName, string name, bool mayCreate, ConfigurationWriteScope unit, CancellationToken ct)
        where T : TImplementationConfiguration
    {
        var whole = RefuseReadWithoutFill(implementationConfiguration);
        if (whole.IsFailure) return Task.FromResult(whole);

        var admitted = Admitted(implementationConfiguration);
        return admitted.IsFailure
            ? Task.FromResult(admitted)
            : WriteMember(implementationConfiguration, domain, implementationName, name, mayCreate, mayReplace: true, unit, ct);
    }

    // One write in a unit of its own: opened here, held to a scope when one is stated, committed on success and rolled back on a failure.
    private async Task<IGenericResult> WriteInOwnUnit<T>(
        T implementationConfiguration, string domain, string implementationName, string name, bool mayCreate, bool mayReplace,
        ConfigurationUnitBounds? bounds, CancellationToken ct)
        where T : TImplementationConfiguration
    {
        var whole = RefuseReadWithoutFill(implementationConfiguration);
        if (whole.IsFailure) return whole;

        var admitted = Admitted(implementationConfiguration);
        if (admitted.IsFailure) return admitted;

        // Checked before the unit is opened: a save naming an implementation nothing is registered
        // for cannot proceed however the transaction goes, so it should not take one out.
        if (!_implementations.ContainsKey(implementationName))
            return Unattached(name, implementationName);

        // What the write needs from other stores is resolved here, before any unit is open (FDW-7256): a read made on another connection while the unit holds
        // locks on rows it wrote waits for the unit, which waits for the read.
        if (this is IConfigurationWritePreparer<TImplementationConfiguration> preparer)
        {
            var prepared = await preparer.Prepare(implementationConfiguration, ct).ConfigureAwait(false);
            if (prepared.IsFailure) return prepared;
        }

        // A place the write states is read and judged here too (FDW-9475), for the same reason.
        var resolved = await ResolveStatedPlace(implementationConfiguration, ct).ConfigureAwait(false);
        if (resolved.IsFailure) return resolved;

        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (unit.IsFailure) return unit;

        await using var scope = unit.Value!;
        scope.Bounds = bounds;
        var saved = await WriteMember(implementationConfiguration, domain, implementationName, name, mayCreate, mayReplace, scope, ct).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            await scope.Rollback(ct).ConfigureAwait(false);
            return saved;
        }

        var committed = await scope.Commit(ct).ConfigureAwait(false);
        return committed.IsSuccess ? saved : committed;
    }

    /// <summary>Saves a record into a unit of work the caller opened and will commit.</summary>
    /// <remarks>
    /// For an operation made of several records — replacing a set rather than writing one — so they
    /// land together. A single save uses the overload without a unit, which opens and commits its own.
    /// </remarks>
    public Task<IGenericResult> Save<T>(
        T implementationConfiguration, string domain, string implementationName, string name,
        ConfigurationWriteScope unit, CancellationToken ct = default)
        where T : TImplementationConfiguration
        => WriteWhole(implementationConfiguration, domain, implementationName, name, mayCreate: true, unit, ct);

    /// <summary>Updates an existing member inside a unit of work the caller opened and will commit.</summary>
    /// <remarks>
    /// The sibling of the unit overload of <c>Save</c> that never creates a member: the record must identify one that exists.
    /// </remarks>
    public Task<IGenericResult> Update<T>(
        T implementationConfiguration, string domain, string implementationName, string name,
        ConfigurationWriteScope unit, CancellationToken ct = default)
        where T : TImplementationConfiguration
        => WriteWhole(implementationConfiguration, domain, implementationName, name, mayCreate: false, unit, ct);

    // Runs one write of a member and, for a provider that observes child removals (FDW-8006), hands it the children the write retired and did
    // not write again, in the same unit. The unit records for this write only, and what it recorded for an enclosing write is put back. For any
    // other provider the write runs as it is.
    private async Task<IGenericResult> ObservingRemovals(
        ConfigurationWriteScope unit, Func<Task<IGenericResult>> write, CancellationToken ct)
    {
        if (this is not IConfigurationChildRemovalObserver<TImplementationConfiguration> observer)
            return await write().ConfigureAwait(false);

        var enclosing = unit.Removals;
        var removals = new ConfigurationChildRemovals(observer.ObservedChildTypes);
        unit.Removals = removals;
        try
        {
            var written = await write().ConfigureAwait(false);
            if (written.IsFailure) return written;

            foreach (var (childType, childIds) in removals.Removed())
            {
                DefaultConfigurationProviderLog.ChildrenRemoved(_logger, typeof(TImplementationConfiguration).Name, childType.Name, childIds.Count);
                var released = await observer.Removed(childType, childIds, unit, ct).ConfigureAwait(false);
                if (released.IsFailure) return released;
            }

            return written;
        }
        finally
        {
            unit.Removals = enclosing;
        }
    }

    private Task<IGenericResult> WriteMember<T>(
        T implementationConfiguration, string domain, string implementationName, string name, bool mayCreate, bool mayReplace,
        ConfigurationWriteScope unit, CancellationToken ct)
        where T : TImplementationConfiguration
        => ObservingRemovals(
            unit,
            () => WriteMemberRows(implementationConfiguration, domain, implementationName, name, mayCreate, mayReplace, unit, ct),
            ct);

    // The order a member's rows are written in (FDW-9273), by write:
    //   - a save that re-versions or moves the domain row (CurrentDomainRow) and a delete (DeleteRows): the implementation's rows first (the children, deepest first),
    //     then the domain row they hang from;
    //   - a save that renames the member and changes nothing else in its domain row (RenameDomainRow): the implementation's rows first, then the domain row's name, in place (a rename leaves the keys as they are);
    //   - a mint (MintDomainRow): the domain row first, then the implementation. A mint writes rows no other write holds, so no write of another member waits on it;
    //   - a save that changes no list field and no name (the reused domain row): the implementation's rows only.
    // So every write of an existing member locks the implementation's rows before the domain row (FDW-9382), and a rename, a re-version and a delete of one member
    // cannot wait on each other in opposite order.
    // Before any of that, every write of an existing member claims it (FDW-9487, ClaimMember in ExistingDomainRow): an update-locked read of its current domain row by
    // Id, held until the unit ends. The order of locks on one member is then one: the claim, then the implementation's rows, then the domain row. A second write of
    // the member waits at its claim and holds nothing of the member while it waits; run r9487f round 12 (optimized locking off) had 36 deadlocks of two writes of one
    // member, one holding the current-row index key and the other the clustered row.
    // What a write keeps in other tables comes after the member's own rows in every write, in one order: its placement (PlaceMinted, UnplaceDeleted), then what
    // other domains keep about it (a save's Written, a delete's RemoveReferences: its descriptions, a role's grants). In run scn5 a delete that retired a
    // permission's description first and a create of another permission that wrote its description last each held the table the other read next, and the
    // server ended one as a deadlock victim. What stops two writes of different members waiting on each other is the read of the current row by its key
    // (the boolean literal of the shared WHERE translation, FDW-9273).
    //
    // The write Save, Update and Create make. Only a Save or a Create (mayCreate) may mint a member; an Update whose record identifies
    // none fails, so a read that outlived its row cannot bring the member back or overwrite one made since under its name.
    // Only a Save or an Update (mayReplace) may write over a member; a Create whose name or Id is taken fails, so a create cannot
    // overwrite the member it collides with.
    private async Task<IGenericResult> WriteMemberRows<T>(
        T implementationConfiguration, string domain, string implementationName, string name, bool mayCreate, bool mayReplace,
        ConfigurationWriteScope unit, CancellationToken ct)
        where T : TImplementationConfiguration
    {
        var writable = WritableImplementation(implementationName, name);
        if (writable.IsFailure) return writable;

        var domainContainer = unit.Container(PathName, _commands.TableName);
        if (domainContainer.IsFailure) return domainContainer;

        // Read on the unit, not the gateway: a second connection blocks on the locks this unit
        // already holds once it has written a record, and waits until the command times out.
        var holderOf = NameHolder(implementationConfiguration, name, unit.SystemContextTenant);
        if (holderOf.IsFailure) return holderOf;

        var existing = await unit.Read<IEnumerable<TDomain>>(holderOf.Value!, Target, ct).ConfigureAwait(false);
        if (!existing.IsSuccess) return existing.ToNewResult<TImplementationConfiguration>();

        implementationConfiguration.Name = name;
        implementationConfiguration.Domain = domain;
        implementationConfiguration.Implementation = implementationName;

        // The name identifies the member, so a row already carrying it is the row to hang from. A name no row carries is a new
        // member, unless the record's Id names a member: then the record is that member under a new name.
        // The two rows are never written apart: a domain row naming an implementation that was not
        // written is the record that fails to compose on the next read.
        var current = OnlyRow(existing.Value, name, implementationConfiguration.Id);
        if (current.IsFailure) return current;
        var target = await CheckTarget(current.Value, implementationConfiguration.Id, name, mayCreate, mayReplace, unit, ct).ConfigureAwait(false);
        if (target.IsFailure) return target;

        var named = await AdmittedName(current.Value, implementationConfiguration, name, unit, ct).ConfigureAwait(false);
        if (named.IsFailure) return named;

        var domainRow = current.Value is { } found
            ? await CurrentDomainRow(found, found.Name, implementationConfiguration, writable.Value!, domainContainer.Value!, unit, ct).ConfigureAwait(false)
            : await RenamedOrMintedDomainRow(name, implementationConfiguration, writable.Value!, domainContainer.Value!, unit, ct).ConfigureAwait(false);
        if (domainRow.IsFailure)
            return DomainRowRefused(domainRow, current.Value is null, name, mayReplace);
        var domainId = domainRow.Value.Id;

        implementationConfiguration.Id = domainId;

        // The implementation fills the Foreign key its container declares to this domain container
        // from the domain row's key values; this provider passes them and names no column.
        if (!KeepsKeys(domainRow.Value.Action))
            unit.RecordNewRow(domainRow.Value.Keys);

        var saved = await writable.Value!.Save(implementationConfiguration, domainContainer.Value!, domainRow.Value.Keys, unit, ct).ConfigureAwait(false);
        if (saved.IsFailure) return saved;

        var kept = await ReusedRowStillCurrent(domainRow.Value, saved.Value, name, unit, ct).ConfigureAwait(false);
        if (kept.IsFailure) return kept;

        var after = await AfterImplementationSaved(implementationConfiguration, name, domainId, domainRow.Value.Action, unit, ct).ConfigureAwait(false);
        if (after.IsFailure) return after;

        DefaultConfigurationProviderLog.DomainRowSaved(
            _logger, typeof(TImplementationConfiguration).Name, name, domainId, domainRow.Value.Action);
        return saved;
    }

    // The read of the member a write's name finds. Where the domain's record holds its tenant, the name is the member's within that tenant: another tenant's member
    // of the same name, which the caller may see, is another member (FDW-9990). Where the record holds no tenant, a system context's tenant limits the name to that
    // tenant's own and the shared rows, as a read by name is limited (FDW-10906).
    private IGenericResult<IDataCommand> NameHolder(TImplementationConfiguration record, string name, Guid? systemTenant)
    {
        var stated = new TDomain();
        if (stated is not ITenantOwnedDomainConfiguration)
            return NameHolder(stated, name, systemTenant);

        var taken = TakeListFields(record, stated);
        return taken.IsFailure ? taken.ToNewResult<IDataCommand>() : NameHolder(stated, name, systemTenant);
    }

    private IGenericResult<IDataCommand> NameHolder(TDomain row, string name, Guid? systemTenant)
        => GenericResult<IDataCommand>.Success(row is ITenantOwnedDomainConfiguration owned
            ? _commands.GetInTenant(DataStoreName, PathName, name, owned.TenantId)
            : _commands.Get(DataStoreName, PathName, name, asOf: null, systemTenant));

    // What follows a member's implementation in its write, in this order (r910: moved out of WriteMemberRows whole, unchanged).
    private async Task<IGenericResult> AfterImplementationSaved<T>(
        T implementationConfiguration, string name, Guid domainId, string action, ConfigurationWriteScope unit, CancellationToken ct)
        where T : TImplementationConfiguration
    {
        // A renamed member's name is written after its implementation, the order every write of an existing member locks in (FDW-9382).
        if (string.Equals(action, RenamedAction, StringComparison.Ordinal))
        {
            var renamed = await RenameDomainRow(domainId, name, unit, ct).ConfigureAwait(false);
            if (renamed.IsFailure) return renamed;
        }

        var placed = await PlaceMinted(implementationConfiguration, action, unit, ct).ConfigureAwait(false);
        if (placed.IsFailure) return placed;

        var put = await PutInBounds(implementationConfiguration, action, unit, ct).ConfigureAwait(false);
        if (put.IsFailure) return put;

        // What a provider that declares it writes more in the unit of every write of a member writes now, on every outcome of the domain row (FDW-6121):
        // a failure returns from here, so the unit rolls back and nothing lands half.
        if (this is IConfigurationWriteObserver<TImplementationConfiguration> observer)
        {
            var observed = await observer.Written(implementationConfiguration, unit, ct).ConfigureAwait(false);
            if (observed.IsFailure) return observed;
        }

        return await StaysInBounds(domainId, name, unit, ct).ConfigureAwait(false);
    }

    // The place a write states for the member it makes, read and judged before its unit opens (FDW-9475): the placement reads the workspace and asks who may add to it on
    // connections of its own, which must not run while the unit holds locks. Nothing to do for a provider that places nothing or a write that states no place of its kind.
    private async Task<IGenericResult> ResolveStatedPlace(TImplementationConfiguration record, CancellationToken ct)
    {
        if (this is not IPlacedConfigurationProvider<TImplementationConfiguration> placing)
            return GenericResult.Success();

        var statedKind = placing.StatedKind(record);
        if (StatedPlacement.Pending(statedKind) is not { } stated)
            return GenericResult.Success();

        if (!placing.TakesStated(record))
            return GenericResult.Failure(DefaultConfigurationProviderLog.PlacementStatedTwice(_logger, statedKind, record.Name, stated.Place));

        var workspace = await placing.Placement.ResolvePlace(new PlacementRequest(statedKind, record.Id, record.Name), stated.Place, ct).ConfigureAwait(false);
        if (workspace.IsFailure) return workspace;

        stated.Resolved(workspace.Value);
        return GenericResult.Success();
    }

    // A member that was just made is placed in the unit that made it, when this provider declares its members are placed and this member still
    // needs it (FDW-3692). A placement that fails fails the write, so the unit rolls back and nothing is made unplaced. A provider that does not
    // declare it, a member that was only changed, and a member that has an owner already are not placed. A member whose write states its place
    // (StatedPlacement, FDW-9475) is placed there instead, and the placement of an unstated member does not run. The kind it is placed as, and whether
    // it may be, are the provider's own when it states them (IStatedPlacementConfigurationProvider: a data view saved through the data set provider).
    private async Task<IGenericResult> PlaceMinted<T>(T record, string action, ConfigurationWriteScope unit, CancellationToken ct)
        where T : TImplementationConfiguration
    {
        if (this is not IPlacedConfigurationProvider<TImplementationConfiguration> placing
            || !string.Equals(action, MintedAction, StringComparison.Ordinal))
            return GenericResult.Success();

        var statedKind = placing.StatedKind(record);
        if (StatedPlacement.Take(statedKind) is { } stated)
        {
            // A member that states an owner of its own and a place besides says two things: refused, so neither is chosen for the caller.
            if (!placing.TakesStated(record))
                return GenericResult.Failure(DefaultConfigurationProviderLog.PlacementStatedTwice(_logger, statedKind, record.Name, stated.Place));

            // The place was read before the unit opened; a write that reached the unit without that read (one into a unit its caller opened) is refused, never read here.
            if (stated.WorkspaceId is not { } workspaceId)
                return GenericResult.Failure(DefaultConfigurationProviderLog.StatedPlaceNotResolved(_logger, statedKind, record.Name, stated.Place));

            var placedIn = await placing.Placement.PlaceIn(new PlacementRequest(statedKind, record.Id, record.Name), workspaceId, unit, ct).ConfigureAwait(false);
            if (placedIn.IsSuccess)
                DefaultConfigurationProviderLog.MemberPlacedAsStated(_logger, typeof(TImplementationConfiguration).Name, record.Name, statedKind, stated.Place);
            return placedIn;
        }

        if (!placing.Needs(record))
            return GenericResult.Success();

        var placed = await placing.Placement.Place(new PlacementRequest(placing.PlacementKind, record.Id, record.Name), unit, ct).ConfigureAwait(false);
        if (placed.IsSuccess)
            DefaultConfigurationProviderLog.MemberPlaced(_logger, typeof(TImplementationConfiguration).Name, record.Name, placing.PlacementKind);
        return placed;
    }

    // The pair of PlaceMinted: a member that is deleted is unplaced in the unit that deletes it, whether or not it was ever placed by this host's
    // setting, so no placement outlives the member (FDW-8470). A placement that fails fails the delete, so the unit rolls back and nothing is half deleted.
    private async Task<IGenericResult> UnplaceDeleted(TDomain row, string implementation, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (this is not IPlacedConfigurationProvider<TImplementationConfiguration> placing)
            return GenericResult.Success();

        // A provider that states the kinds its implementations are linked as (FDW-8740) is unplaced from each; any other, from the kind it places.
        IReadOnlyList<string> kinds = this is IWorkspaceLinkedConfigurationProvider<TImplementationConfiguration> linked ? linked.LinkKinds(implementation) : [placing.PlacementKind];
        foreach (var kind in kinds)
        {
            var unplaced = await placing.Placement.Unplace(new PlacementRequest(kind, row.Id, row.Name), unit, ct).ConfigureAwait(false);
            if (unplaced.IsFailure) return unplaced;

            DefaultConfigurationProviderLog.MemberUnplaced(_logger, typeof(TImplementationConfiguration).Name, row.Name, kind);
        }

        return GenericResult.Success();
    }

    // The provider that writes an implementation, which has to join the caller's unit of work.
    // A minted domain row goes back with an implementation that is refused, because the caller
    // rolls the whole unit back. One left behind names an implementation that does not exist, and
    // every later read of that name fails to compose.
    private IGenericResult<IConfigurationWriteParticipant<TImplementationConfiguration>> WritableImplementation(
        string implementationName, string name)
    {
        if (!_implementations.TryGetValue(implementationName, out var provider))
            return Unattached(name, implementationName).ToNewResult<IConfigurationWriteParticipant<TImplementationConfiguration>>();

        return provider is IConfigurationWriteParticipant<TImplementationConfiguration> writable
            ? GenericResult<IConfigurationWriteParticipant<TImplementationConfiguration>>.Success(writable)
            : GenericResult<IConfigurationWriteParticipant<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ProviderCannotJoinWrite(_logger, name, provider.GetType().ToString()));
    }

    // A new member's domain row refused by the store as a conflict: the read in this unit found no row under the name, and the table's unique index on the
    // current name (or Id) refused the insert, so another request made the member after that read. Under READ_COMMITTED_SNAPSHOT a read takes no lock and two
    // writes of one new name both read none (FDW-9487); the index is what keeps one member under a name. A Create answers as it does when its read finds the
    // member (CreateTargetExists); a Save, which would have replaced it, answers that the member was made at the same time. Neither is retried.
    // Any other refusal, and any refusal of an existing member's domain row, is returned as it is.
    private IGenericResult DomainRowRefused(IGenericResult refused, bool minted, string name, bool mayReplace)
    {
        if (!minted || !FailureCategory.IsConflict(refused))
            return refused;

        DefaultConfigurationProviderLog.MintRefusedAsConflict(_logger, typeof(TImplementationConfiguration).Name, name);
        return GenericResult.Failure(mayReplace
            ? DefaultConfigurationProviderLog.SaveMadeConcurrently(_logger, typeof(TImplementationConfiguration).Name, name)
            : DefaultConfigurationProviderLog.CreateTargetExists(_logger, typeof(TImplementationConfiguration).Name, name));
    }

    // Whether two answers for one domain row are the same version of it: every field both carry holds the same value. A new version has a new Physical key
    // (RowId), so a row another write put in place of the one read differs there. Binary values are compared by content.
    private static bool SameVersion(IReadOnlyDictionary<string, object?> read, IReadOnlyDictionary<string, object?> other, out int compared)
    {
        compared = 0;
        foreach (var field in read)
        {
            if (!other.TryGetValue(field.Key, out var value)) continue;
            compared++;
            var same = field.Value is byte[] left && value is byte[] right ? left.AsSpan().SequenceEqual(right) : Equals(field.Value, value);
            if (!same) return false;
        }

        return true;
    }

    // A retire of a member's domain row by its durable Id closes whatever version is current when the retire runs, and answers the rows it closed (their
    // Logical key and the fields children hang from). Under READ_COMMITTED_SNAPSHOT the read this unit made takes no lock, so another write may have put a new
    // version in place since (FDW-9487): the retire then waited for that write and closed its version, not the one read. That is refused as a conflict, and the
    // unit rolls back, so the other write's version is current again and nothing this write did lands. A retire that answers rows sharing no field with the read
    // cannot be judged and fails.
    private IGenericResult RetiredTheReadVersion(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> retired, IReadOnlyDictionary<string, object?> read, string name)
    {
        foreach (var row in retired)
        {
            if (!SameVersion(read, row, out var compared))
                return GenericResult.Failure(
                    DefaultConfigurationProviderLog.MemberReplacedConcurrently(_logger, typeof(TImplementationConfiguration).Name, name));
            if (compared == 0)
                return GenericResult.Failure(
                    DefaultConfigurationProviderLog.RetireNotComparable(_logger, typeof(TImplementationConfiguration).Name, name, _commands.TableName));
        }

        return GenericResult.Success();
    }

    // A write that keeps the member's domain row hangs its implementation from the version of that row it read, and writes no domain row, so no retire of
    // it can catch a version another write put in place (FDW-9487). Its implementation write retires the rows under that version: one or more when the
    // version is still current, none when another write re-versioned the member after this write read it (or the member never had an implementation,
    // which this write repairs). On none, the domain row is read again in the unit, after the implementation write waited for any write that held it:
    // another version, or none, means the implementation just written hangs from a retired row, and the write is refused as a conflict.
    private async Task<IGenericResult> ReusedRowStillCurrent(
        (Guid Id, IReadOnlyDictionary<string, object?> Keys, string Action) domainRow, ConfigurationWriteResult? saved,
        string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (!string.Equals(domainRow.Action, ReusedAction, StringComparison.Ordinal) || saved is { Retired.Count: > 0 })
            return GenericResult.Success();

        var now = await DomainRowFields(domainRow.Id, unit, ct).ConfigureAwait(false);
        if (now.IsFailure) return now;

        if (now.Value is not { } row || !SameVersion(domainRow.Keys, row, out _))
            return GenericResult.Failure(DefaultConfigurationProviderLog.MemberReplacedConcurrently(_logger, typeof(TImplementationConfiguration).Name, name));

        DefaultConfigurationProviderLog.ReusedRowStillCurrent(_logger, typeof(TImplementationConfiguration).Name, name);
        return GenericResult.Success();
    }

    // Retires the current version of a member's domain row for the new version that follows it, and fails when there is none (another write removed the member
    // after this unit read it) or when the version it closed is not the one read (RetiredTheReadVersion).
    private async Task<IGenericResult> RetireReadDomainRow(
        TDomain current, IReadOnlyDictionary<string, object?> read, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var retired = await unit.Write(_commands.Supersede(DataStoreName, PathName, current.Id), Target, ct).ConfigureAwait(false);
        if (retired.IsFailure) return retired;
        if (retired.Value!.Retired.Count == 0)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, current.Id.ToString()));

        return RetiredTheReadVersion(retired.Value.Retired, read, current.Name);
    }

    // Marks a member's domain row deleted, and fails when the version it closed is not the one the delete read (RetiredTheReadVersion). A retire that answered
    // nothing found the member already removed, which is what the delete asks for: the answer is then the implementation's delete, as it was before this
    // method was taken out of DeleteRows (FDW-9487, FDW007).
    private async Task<IGenericResult> DeleteReadDomainRow(
        TDomain row, IReadOnlyDictionary<string, object?> read, IGenericResult implementationRemoved, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var closed = await unit.Write(_commands.Delete(DataStoreName, PathName, row.Id), Target, ct).ConfigureAwait(false);
        if (closed.IsFailure) return closed;

        return closed.Value is { } answer
            ? RetiredTheReadVersion(answer.Retired, read, row.Name)
            : implementationRemoved;
    }

    // What the kind of write requires of the member the record names: a Save requires that a member found by the name alone is the writer's, an Update requires a member
    // (under a system context also the writer's), a Create requires none.
    private Task<IGenericResult> CheckTarget(
        TDomain? holder, Guid recordId, string name, bool mayCreate, bool mayReplace, ConfigurationWriteScope unit, CancellationToken ct)
        => !mayCreate ? UpdateTarget(holder, recordId, name, unit, ct)
            : !mayReplace ? CreateTarget(holder, recordId, name, unit, ct)
            : SaveTarget(holder, recordId, name, unit, ct);

    /// <summary>Refuses an update whose record identifies no existing member.</summary>
    /// <remarks>
    /// The row under the name is the member when the record carries no Id (the name identifies it) or carries that row's Id. Otherwise the
    /// record's Id has to name a member: the same member under another name is a rename, and another member is refused further on as one
    /// member saved under the name of another. A record with no Id and no row under its name, or an Id that names no member, is a read
    /// that outlived its row, so it fails where a save would mint a member (or write over one made since under the same name).
    /// Under a system context a member found by the name alone is the writer's own, as for a save (FDW-10946).
    /// </remarks>
    private async Task<IGenericResult> UpdateTarget(
        TDomain? holder, Guid recordId, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (holder is not null && (recordId == Guid.Empty || recordId == holder.Id))
            return unit.SystemContextTenant is null
                ? GenericResult.Success()
                : await SaveTarget(holder, recordId, name, unit, ct).ConfigureAwait(false);

        if (recordId == Guid.Empty)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.UpdateTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, name));

        var named = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, recordId), Target, ct).ConfigureAwait(false);
        if (!named.IsSuccess) return named.ToNewResult<TImplementationConfiguration>();

        return named.Value?.FirstOrDefault() is not null
            ? GenericResult.Success()
            : GenericResult.Failure(
                DefaultConfigurationProviderLog.UpdateTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, name));
    }

    /// <summary>Refuses a create whose name or Id already identifies a member.</summary>
    /// <remarks>
    /// A row under the name is a member, so the create fails. A record that carries an Id is refused too when that Id names a member: written
    /// under a free name it would rename that member, which is an update and not a create.
    /// </remarks>
    private async Task<IGenericResult> CreateTarget(
        TDomain? holder, Guid recordId, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (holder is not null)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.CreateTargetExists(_logger, typeof(TImplementationConfiguration).Name, name));

        if (recordId == Guid.Empty)
            return GenericResult.Success();

        var named = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, recordId), Target, ct).ConfigureAwait(false);
        if (!named.IsSuccess) return named.ToNewResult<TImplementationConfiguration>();

        return named.Value?.FirstOrDefault() is not null
            ? GenericResult.Failure(
                DefaultConfigurationProviderLog.CreateTargetExists(_logger, typeof(TImplementationConfiguration).Name, name))
            : GenericResult.Success();
    }

    /// <summary>The domain row a save of an existing member hangs its implementation from.</summary>
    /// <remarks>
    /// The current row itself when the list fields the save carries are the ones it holds -- the common
    /// case, and the only one for a domain that lists nothing. Otherwise a new version of it, because a
    /// domain row is versioned on write like any other: the implementation under the old version is
    /// superseded by that version's keys, the old row is superseded, and the new row is inserted with
    /// the columns the record does not map carried over from the old one. Those are the row's tenancy
    /// among them; they are found as the columns the container declares that the record leaves
    /// unmapped, so no column is named here and none can be forgotten when one is added.
    /// A save that also renames the member gives the name it is to have: the new version is written with it, and a row that is
    /// reused is given it in place after the implementation (see <see cref="RenameDomainRow"/>), so a rename never drops what else the save changed (FDW-9987).
    /// </remarks>
    [ConventionOverride(MaxCyclomaticComplexity = 16)]  // Why: one branch per refusal plus the reuse, move and re-version paths (FDW-10332).
    private async Task<IGenericResult<(Guid Id, IReadOnlyDictionary<string, object?> Keys, string Action)>> CurrentDomainRow(
        TDomain current,
        string name,
        TImplementationConfiguration implementation,
        IConfigurationWriteParticipant<TImplementationConfiguration> writable,
        IDataContainer domainContainer,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var stored = await ExistingDomainRow(current, unit, ct).ConfigureAwait(false);
        if (stored.IsFailure) return stored.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        // A record of another implementation than the stored one moves the member (FDW-6806): the domain row takes the new implementation, the
        // old implementation's row and children are retired, and the new implementation's are written under the same Id, all in this unit.
        var moves = !string.Equals(current.Implementation, implementation.Implementation, StringComparison.Ordinal);
        var wanted = new TDomain
        {
            Id = current.Id,
            Name = name,
            Domain = current.Domain,
            Implementation = moves ? implementation.Implementation : current.Implementation,
        };
        var taken = TakeListFields(implementation, wanted);
        if (taken.IsFailure) return taken.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        var mapper = PocoMapperCollection.ByName(typeof(TDomain).Name);
        var held = mapper.MapToParameters(current);
        var carried = mapper.MapToParameters(wanted);
        var listed = ListFields();
        if (listed.IsFailure) return listed.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        var unchanged = listed.Value!.All(field => Equals(held[field], carried[field]));
        if (!moves && unchanged)
            return GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Success(
                (current.Id, stored.Value.Keys, string.Equals(name, current.Name, StringComparison.Ordinal) ? ReusedAction : RenamedAction));

        var leaving = Superseding(current, writable, moves);
        if (leaving.IsFailure) return leaving.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();
        var superseding = leaving.Value!;

        // The implementation goes first, while the row it hangs from is still current: the security
        // predicate on its table reaches the domain row through its key.
        var superseded = await superseding.Supersede(domainContainer, stored.Value.Keys, unit, ct).ConfigureAwait(false);
        if (superseded.IsFailure) return superseded.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        // A move that changes no list field has nothing to version, and a domain table whose Id index is unfiltered cannot hold a second row under the Id.
        // A move that also renames the member writes the name with the implementation (FDW-9987).
        if (unchanged)
            return await MoveDomainRow(current.Id, wanted.Implementation!, name, stored.Value.Keys, unit, ct).ConfigureAwait(false);

        var retired = await RetireReadDomainRow(current, stored.Value.Keys, unit, ct).ConfigureAwait(false);
        if (retired.IsFailure) return retired.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        var written = await unit.Write(
            _commands.Insert(DataStoreName, PathName, wanted, Carried(stored.Value.Keys)), Target, ct).ConfigureAwait(false);
        if (written.IsFailure) return written.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        return written.Value?.Written is { } keys
            ? GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Success((wanted.Id, keys, moves ? MovedAction : "reversioned"))
            : GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Failure(
                DefaultConfigurationProviderLog.WriteReturnedNoRow(_logger, _commands.TableName));
    }

    // The participant that retires the rows hanging from the domain row's current version: the stored implementation's, which on a move
    // (FDW-6806) is not the one the record is written by.
    private IGenericResult<IConfigurationSupersedeParticipant<TImplementationConfiguration>> Superseding(
        TDomain current, IConfigurationWriteParticipant<TImplementationConfiguration> writable, bool moves)
    {
        var leaving = moves ? WritableImplementation(current.Implementation ?? string.Empty, current.Name) : GenericResult<IConfigurationWriteParticipant<TImplementationConfiguration>>.Success(writable);
        if (leaving.IsFailure) return leaving.ToNewResult<IConfigurationSupersedeParticipant<TImplementationConfiguration>>();

        return leaving.Value is IConfigurationSupersedeParticipant<TImplementationConfiguration> superseding
            ? GenericResult<IConfigurationSupersedeParticipant<TImplementationConfiguration>>.Success(superseding)
            : GenericResult<IConfigurationSupersedeParticipant<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ProviderCannotSupersede(_logger, current.Name, leaving.Value!.GetType().ToString()));
    }

    // Whether the write may use the name: a name a row holds, by the member it belongs to; a name no row holds, by the provider's gate (FDW-10905), where it declares one.
    private Task<IGenericResult> AdmittedName(
        TDomain? holder, TImplementationConfiguration record, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (holder is not null)
            return RefuseOtherMembersName(holder, record.Id, name, unit, ct);

        return this is IConfigurationNameGate<TImplementationConfiguration> gate
            ? gate.AdmitsName(record, name, unit, ct)
            : Task.FromResult(GenericResult.Success());
    }

    /// <summary>Refuses a record that is one member saved under the name of another.</summary>
    /// <remarks>
    /// A record carrying the Id of a current member is that member. The row that carries the name is the row the save writes into, so a record
    /// that is member A saved under member B's name would overwrite B and leave A as it was. A record whose Id names no member (a create that
    /// states no Id is given a fresh one, a create that states one keeps it) is a new record and saves into the row that carries the name, as it always did.
    /// </remarks>
    private async Task<IGenericResult> RefuseOtherMembersName(
        TDomain holder, Guid recordId, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (recordId == Guid.Empty || recordId == holder.Id)
            return GenericResult.Success();

        var named = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, recordId), Target, ct).ConfigureAwait(false);
        if (!named.IsSuccess) return named.ToNewResult<TImplementationConfiguration>();

        return named.Value?.FirstOrDefault() is not null
            ? GenericResult.Failure(DefaultConfigurationProviderLog.NameHeldByAnotherMember(_logger, typeof(TImplementationConfiguration).Name, name, recordId))
            : GenericResult.Success();
    }

    /// <summary>The domain row a record with no row under its name hangs from: the member its Id names, renamed, or a new member.</summary>
    /// <remarks>
    /// A member's durable identity is its Id and its name is an attribute of it, so a loaded member saved under another name is the
    /// same member renamed. Reading it as a new member left the old one current beside it. A record whose Id names no member is a new
    /// member and keeps the Id it states; a record that states none is given a fresh one.
    /// </remarks>
    private async Task<IGenericResult<(Guid Id, IReadOnlyDictionary<string, object?> Keys, string Action)>> RenamedOrMintedDomainRow(
        string name,
        TImplementationConfiguration implementation,
        IConfigurationWriteParticipant<TImplementationConfiguration> writable,
        IDataContainer domainContainer,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        if (implementation.Id == Guid.Empty)
            return await MintDomainRow(name, implementation, unit, ct).ConfigureAwait(false);

        var named = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, implementation.Id), Target, ct).ConfigureAwait(false);
        if (!named.IsSuccess) return named.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        if (named.Value?.FirstOrDefault() is not { } renamed)
            return await MintDomainRow(name, implementation, unit, ct).ConfigureAwait(false);

        var admitted = await AdmittedRename(renamed.Id, renamed.Name, name, ct).ConfigureAwait(false);
        if (admitted.IsFailure) return admitted.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        // What else the save changes in the row is written as in any save of an existing member (FDW-9987).
        return await CurrentDomainRow(renamed, name, implementation, writable, domainContainer, unit, ct).ConfigureAwait(false);
    }

    /// <summary>Gives a member's domain row its new name, in place, after the implementation's rows are saved.</summary>
    /// <remarks>
    /// Why in place and not a new version of the row: a save that changes the name alone changes no list field, so there is nothing to version, and a domain table that declares
    /// its unique index on Id without a version filter cannot hold a second row under the Id (FDW-3082). A domain that lists fields (data sets, data
    /// stores, glossary terms, categories) declares the index filtered on IsCurrent, so a change to one of those fields is a new version under the same
    /// Id (see <c>CurrentDomainRow</c>); other tables cite that Id and the owning domain checks the citation (<c>ICitedConfigurations</c>, FDW-6221).
    /// The implementation is saved against the same row's keys first and the name is written last: a rename leaves the keys as they are, and a
    /// delete and a re-version of the member write the implementation's rows before the domain row, so every write of an existing member takes
    /// the implementation first (FDW-9382).
    /// </remarks>
    private async Task<IGenericResult> RenameDomainRow(Guid id, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var update = CmdBuilders.Update.In<DomainRowRename>(_commands.TableName)
            .DataStore(DataStoreName)
            .Path(PathName)
            .Where("Id", id)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .SeekingRows()
            .Value(new DomainRowRename { Name = name });
        // Through the scope's write path, so the domain row's cached reads are dropped after the commit (FDW-4782).
        var renamed = await unit.Execute<int>(update.Command, update.Target, ct).ConfigureAwait(false);
        if (!renamed.IsSuccess) return renamed;

        return renamed.Value != 1
            ? GenericResult.Failure(DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()))
            : GenericResult.Success();
    }

    /// <summary>Gives a member's domain row the implementation it moves to, and the name it is to have, in place, after the old implementation's rows are retired.</summary>
    /// <remarks>
    /// Why in place: the move changes no list field, so there is nothing to version, and a domain table that declares its unique index on Id without a
    /// version filter cannot hold a second row under the Id (FDW-3082, FDW-6806). The row keeps its keys, so what hangs from it stays; the new
    /// implementation's rows are inserted under them.
    /// </remarks>
    private async Task<IGenericResult<(Guid Id, IReadOnlyDictionary<string, object?> Keys, string Action)>> MoveDomainRow(
        Guid id, string implementation, string name, IReadOnlyDictionary<string, object?> keys, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var update = CmdBuilders.Update.In<DomainRowMove>(_commands.TableName)
            .DataStore(DataStoreName)
            .Path(PathName)
            .Where("Id", id)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .SeekingRows()
            .Value(new DomainRowMove { Implementation = implementation, Name = name });
        // Through the scope's write path, so the domain row's cached reads are dropped after the commit (FDW-4782).
        var moved = await unit.Execute<int>(update.Command, update.Target, ct).ConfigureAwait(false);
        if (!moved.IsSuccess) return moved.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        return moved.Value != 1
            ? GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Failure(
                DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()))
            : GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Success((id, keys, MovedAction));
    }

    // The columns the row holds that the record does not map, as the store returned them.
    private static Dictionary<string, object?> Carried(IReadOnlyDictionary<string, object?> stored)
    {
        var mapped = PocoMapperCollection.ByName(typeof(TDomain).Name).GetPropertyNames();
        var carried = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var column in stored)
        {
            if (!mapped.Contains(column.Key, StringComparer.Ordinal))
                carried[column.Key] = column.Value;
        }

        return carried;
    }

    /// <summary>The key values of a domain row that already exists, read with all its configured fields, and the member claimed.</summary>
    /// <remarks>
    /// The first read of every write of an existing member: a save that re-versions, moves or reuses the domain row (CurrentDomainRow), a
    /// rename by Id (RenamedOrMintedDomainRow) and a delete (DeleteRows); a change of some fields (ChangeIn) claims the same way. Nothing of
    /// the member is written before it, so the claim it ends with comes before every write of the member's rows (see ClaimMember).
    /// </remarks>
    private async Task<IGenericResult<(Guid Id, IReadOnlyDictionary<string, object?> Keys)>> ExistingDomainRow(
        TDomain row, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var fields = await DomainRowFields(row.Id, unit, ct).ConfigureAwait(false);
        if (!fields.IsSuccess) return fields.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>)>();

        if (fields.Value is not { } values)
            return GenericResult<(Guid, IReadOnlyDictionary<string, object?>)>.Failure(
                DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, row.Id.ToString()));

        var claimed = await ClaimMember(row, values, unit, ct).ConfigureAwait(false);
        if (claimed.IsFailure) return claimed.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>)>();

        var inBounds = await InBounds(row.Id, unit, ct).ConfigureAwait(false);
        return inBounds.IsSuccess
            ? GenericResult<(Guid, IReadOnlyDictionary<string, object?>)>.Success((row.Id, values))
            : inBounds.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>)>();
    }

    // A write claims the member it writes before it writes any of the member's rows (FDW-9487): an update-locked, row-locked read of the
    // member's current domain row by Id, found by an index seek and held until the unit ends. Two writes of one member then never hold
    // the member's rows in opposite order (round 12: one held the current-row index key and waited for the clustered row, the other held
    // the clustered row and waited for the index key): the second waits here, before it holds any of them. When the first unit ends, the
    // claim reads what it committed, and a member the first write replaced or removed is not written over: another version than the one
    // this write read answers MemberReplacedConcurrently (409), and no current row answers DomainRowNotFound, unless a plain read now finds
    // one, which a replacement under another row is. A create claims nothing: the table's unique index answers two creates of one member.
    private async Task<IGenericResult> ClaimMember(
        TDomain row, IReadOnlyDictionary<string, object?> read, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var claimed = await unit.Read<IEnumerable<Dictionary<string, object?>>>(_commands.Claim(row.Id), Target, ct).ConfigureAwait(false);
        if (!claimed.IsSuccess) return claimed;

        if (claimed.Value?.FirstOrDefault() is { } held)
        {
            if (!SameVersion(read, held, out _))
                return GenericResult.Failure(
                    DefaultConfigurationProviderLog.MemberReplacedConcurrently(_logger, typeof(TImplementationConfiguration).Name, row.Name));

            DefaultConfigurationProviderLog.MemberClaimed(_logger, typeof(TImplementationConfiguration).Name, row.Name, _commands.TableName);
            return GenericResult.Success();
        }

        var now = await DomainRowFields(row.Id, unit, ct).ConfigureAwait(false);
        if (now.IsFailure) return now;

        return GenericResult.Failure(now.Value is null
            ? DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, row.Id.ToString())
            : DefaultConfigurationProviderLog.MemberReplacedConcurrently(_logger, typeof(TImplementationConfiguration).Name, row.Name));
    }

    // A domain row's configured fields, its keys among them; null when no current row has the id.
    private async Task<IGenericResult<IReadOnlyDictionary<string, object?>?>> DomainRowFields(
        Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var fields = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            _commands.Get(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        return fields.IsSuccess
            ? GenericResult<IReadOnlyDictionary<string, object?>?>.Success(fields.Value?.FirstOrDefault())
            : fields.ToNewResult<IReadOnlyDictionary<string, object?>?>();
    }

    /// <summary>Writes the domain row a new record hangs from, inside the record's unit of work.</summary>
    /// <remarks>
    /// The row is minted and written in one step because it exists only to own the implementation that
    /// follows it in the same unit; neither is ever written without the other. The row takes the Id the record
    /// states, because a caller that names a new member's Id before it is saved (an organization naming its default
    /// workspace, FDW-4266) must find the member under that Id; a record that states none is given a version-7 Id.
    /// A stated Id a row already holds is refused by the table's unique index, never replaced. It carries the list
    /// fields the implementation holds. The write returns the row's key values, which the
    /// implementation's Foreign key is filled from.
    /// </remarks>
    private async Task<IGenericResult<(Guid Id, IReadOnlyDictionary<string, object?> Keys, string Action)>> MintDomainRow(
        string name,
        TImplementationConfiguration implementation,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var record = new TDomain
        {
            Id = implementation.Id == Guid.Empty ? Guid.CreateVersion7() : implementation.Id,
            Name = name,
            Domain = implementation.Domain,
            Implementation = implementation.Implementation,
        };
        var taken = TakeListFields(implementation, record);
        if (taken.IsFailure) return taken.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        var written = await unit.Write(
            _commands.Create(DataStoreName, PathName, record), Target, ct).ConfigureAwait(false);
        if (written.IsFailure) return written.ToNewResult<(Guid, IReadOnlyDictionary<string, object?>, string)>();

        return written.Value?.Written is { } keys
            ? GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Success((record.Id, keys, MintedAction))
            : GenericResult<(Guid, IReadOnlyDictionary<string, object?>, string)>.Failure(
                DefaultConfigurationProviderLog.WriteReturnedNoRow(_logger, _commands.TableName));
    }

    /// <inheritdoc/>
    public Task<IGenericResult> Delete(Guid id, CancellationToken ct = default) => DeleteInOwnUnit(id, null, ct);

    // One delete in a unit of its own, held to a scope when one is stated.
    private async Task<IGenericResult> DeleteInOwnUnit(Guid id, ConfigurationUnitBounds? bounds, CancellationToken ct)
    {
        // The gate is asked in the unit overload, once the row the id names has been read: a removal is judged by the stored name (FDW-9293).
        var scope = await BeginWriteScope(ct).ConfigureAwait(false);
        if (scope.IsFailure) return scope;

        await using var unit = scope.Value!;
        unit.Bounds = bounds;
        var removed = await Delete(id, unit, ct).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            await unit.Rollback(ct).ConfigureAwait(false);
            return removed;
        }

        return await unit.Commit(ct).ConfigureAwait(false);
    }

    /// <summary>Deletes a record into a unit of work the caller opened and will commit.</summary>
    /// <remarks>
    /// For an operation made of several records, so they retire together. A single delete uses the
    /// overload without a unit, which opens and commits its own.
    /// </remarks>
    public Task<IGenericResult> Delete(Guid id, ConfigurationWriteScope unit, CancellationToken ct = default)
    {
        return ObservingRemovals(unit, () => DeleteRows(id, unit, ct), ct);
    }

    private async Task<IGenericResult> DeleteRows(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var found = await ResolveRowForDelete(id, unit, ct).ConfigureAwait(false);
        if (found.IsFailure) return found;
        if (found.Value is not { } row)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.DeleteTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()));

        // Asked of the name the id's row stores, before anything is written (FDW-8232, FDW-9293): an id that is no row was refused above, never judged as a name.
        var admitted = AdmittedRemoval(id, row.Name);
        if (admitted.IsFailure) return admitted;

        if (row.Implementation is not { } implementation || !_implementations.TryGetValue(implementation, out var provider))
            return Unattached(row.Name, row.Implementation);

        // The implementation goes first: a domain row whose implementation outlived it is a row
        // that names something no longer there. Both retire in one unit, so neither can outlive the
        // other however the other fails. It is also the order every other write of an existing member locks them in (see the comment above WriteMemberRows).
        if (provider is not IConfigurationWriteParticipant<TImplementationConfiguration> writable)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.ProviderCannotJoinWrite(_logger, row.Name, provider.GetType().ToString()));

        var domainContainer = unit.Container(PathName, _commands.TableName);
        if (domainContainer.IsFailure) return domainContainer;

        var domainRow = await ExistingDomainRow(row, unit, ct).ConfigureAwait(false);
        if (domainRow.IsFailure) return domainRow;

        IGenericResult removed = await writable.Delete(domainContainer.Value!, domainRow.Value.Keys, unit, ct).ConfigureAwait(false);
        if (removed.IsFailure) return removed;

        // The version this delete read is the one it removes (FDW-9487): an update that committed after the read re-versioned the member and hangs its
        // implementation from the new version, which this delete must not mark deleted beside a current implementation. A retire that closed nothing found the
        // member already removed, which is what the delete asks for.
        removed = await DeleteReadDomainRow(row, domainRow.Value.Keys, removed, unit, ct).ConfigureAwait(false);
        if (removed.IsFailure) return removed;

        var letGo = await ReleaseDeleted(row, implementation, unit, ct).ConfigureAwait(false);
        if (letGo.IsFailure) return letGo;

        DefaultConfigurationProviderLog.DomainRowDeleted(_logger, typeof(TImplementationConfiguration).Name, row.Id);
        return removed;
    }

    // A member that is placed is unplaced in this unit (FDW-8470), one that is in apps is taken out of them whether or not its domain is placed (FDW-10000), and what
    // other domains hold about it is removed (FDW-5222): a member removed while something still refers to it leaves that reference pointing at nothing, and the next
    // read that follows it fails. All come after the member's own rows, the order a save writes them in (see the comment above WriteMemberRows); the unit commits all
    // of it or none.
    private async Task<IGenericResult> ReleaseDeleted(TDomain row, string implementation, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var unplaced = await UnplaceDeleted(row, implementation, unit, ct).ConfigureAwait(false);
        if (unplaced.IsFailure) return unplaced;

        if (this is IAppLinkedConfigurationProvider<TImplementationConfiguration> inApps)
        {
            var takenOut = await inApps.AppLinks.Release(new AppLinkRequest(inApps.AppLinkKind, row.Id, row.Name), unit, ct).ConfigureAwait(false);
            if (takenOut.IsFailure) return takenOut;
        }

        return this is IReferencedConfigurationProvider<TImplementationConfiguration> referenced
            ? await referenced.RemoveReferences(row.Id, unit, ct).ConfigureAwait(false)
            : GenericResult.Success();
    }

    /// <summary>Rereads a member in one unit of work, changes that record, and writes it only if no other change got there first (FDW-8366).</summary>
    /// <remarks>
    /// <para>
    /// For a change to some of a member's fields. <c>Update</c> writes the whole record it is given, so a copy that is old, from a cache or
    /// from a request that overlaps another, writes old values over newer ones. This writes the stored record with only the change made.
    /// </para>
    /// <para>
    /// The version is read before anything the write uses. A change to a field the domain row holds also replaces the implementation's
    /// version, so any change after that read makes this one a conflict: the caller is told and may send it again. Nothing is retried here.
    /// </para>
    /// <para>Protected: a domain offers it only when its records can be reread whole inside a unit.</para>
    /// </remarks>
    /// <param name="id">The member's durable id.</param>
    /// <param name="change">Makes the change to the stored record, or refuses it; nothing is written when it refuses.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The record as it was written; otherwise why nothing was.</returns>
    protected async Task<IGenericResult<TImplementationConfiguration>> ChangeStored(
        Guid id, Func<TImplementationConfiguration, IGenericResult> change, CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (unit.IsFailure) return unit.ToNewResult<TImplementationConfiguration>();

        await using var scope = unit.Value!;
        var changed = await ChangeIn(id, change, scope, ct).ConfigureAwait(false);
        if (changed.IsFailure)
        {
            await scope.Rollback(ct).ConfigureAwait(false);
            return changed;
        }

        var committed = await scope.Commit(ct).ConfigureAwait(false);
        return committed.IsSuccess ? changed : committed.ToNewResult<TImplementationConfiguration>();
    }

    /// <summary>Runs a write on the member of a name, which is read from the store and held until the write ends (FDW-10293).</summary>
    /// <remarks>
    /// The name is read in a unit of work, which no cache answers, and the member is claimed as a write of it claims it: a delete of it waits
    /// until the write ends, so what is written for it names a member that is there.
    /// </remarks>
    /// <param name="name">The member's name.</param>
    /// <param name="write">The write, given the member's durable id, its stored name and the unit that holds it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member's durable id; null when no member has the name, and nothing is written; otherwise why the write was not made.</returns>
    public async Task<IGenericResult<Guid?>> WriteHolding(
        string name, Func<Guid, string, ConfigurationWriteScope, Task<IGenericResult>> write, CancellationToken cancellationToken = default)
    {
        var unit = await BeginWriteScope(cancellationToken).ConfigureAwait(false);
        if (unit.IsFailure) return unit.ToNewResult<Guid?>();

        await using var scope = unit.Value!;
        var held = await HoldIn(name, write, scope, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
        {
            await scope.Rollback(cancellationToken).ConfigureAwait(false);
            return held;
        }

        var committed = await scope.Commit(cancellationToken).ConfigureAwait(false);
        return committed.IsSuccess ? held : committed.ToNewResult<Guid?>();
    }

    private async Task<IGenericResult<Guid?>> HoldIn(
        string name, Func<Guid, string, ConfigurationWriteScope, Task<IGenericResult>> write, ConfigurationWriteScope unit, CancellationToken ct)
    {
        // A write by name under a system context changes the writing tenant's own member of the name, never a shared one or another tenant's (FDW-10867).
        var held = unit.SystemContextTenant is { } tenant && _commands.TableCarriesTenant
            ? _commands.GetInTenant(DataStoreName, PathName, name, tenant)
            : _commands.Find(DataStoreName, PathName, name);
        var rows = await unit.Read<IEnumerable<TDomain>>(held, Target, ct).ConfigureAwait(false);
        if (!rows.IsSuccess) return rows.ToNewResult<Guid?>();

        var row = OnlyRow(rows.Value, name);
        if (row.IsFailure) return row.ToNewResult<Guid?>();
        if (row.Value is not { } member) return GenericResult<Guid?>.Success(null);

        var claimed = await ExistingDomainRow(member, unit, ct).ConfigureAwait(false);
        if (claimed.IsFailure) return claimed.ToNewResult<Guid?>();

        var written = await write(member.Id, member.Name, unit).ConfigureAwait(false);
        return written.IsSuccess ? GenericResult<Guid?>.Success(member.Id) : written.ToNewResult<Guid?>();
    }

    /// <summary>Reads a member from the store and never from a cache (FDW-8366).</summary>
    /// <remarks>It reads in a unit of work, which no cache answers, and ends it without writing. A failed read is answered as it is.</remarks>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The member; null when there is none; otherwise why it could not be read.</returns>
    protected async Task<IGenericResult<TImplementationConfiguration>> GetStored(Guid id, CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (unit.IsFailure) return unit.ToNewResult<TImplementationConfiguration>();

        await using var scope = unit.Value!;
        var read = await ReadOnce(id, scope, ct).ConfigureAwait(false);
        await scope.Rollback(ct).ConfigureAwait(false);
        return read;
    }

    // Two reads: the domain row, which also says which provider holds the record, and the record. Nothing is written from them, so no
    // version is read, and the domain row is not read again after one.
    private async Task<IGenericResult<TImplementationConfiguration>> ReadOnce(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var holder = await Holder(id, unit, ct).ConfigureAwait(false);
        if (holder.IsFailure) return holder.ToNewResult<TImplementationConfiguration>();

        return holder.Value is { Row: { } row, Participant: { } participant }
            ? await StoredRecord(id, row, participant, unit, ct).ConfigureAwait(false)
            : GenericResult<TImplementationConfiguration>.Success(default!);
    }

    private async Task<IGenericResult<TImplementationConfiguration>> ChangeIn(
        Guid id, Func<TImplementationConfiguration, IGenericResult> change, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var read = await ReadMember(id, unit, ct).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<TImplementationConfiguration>();
        if (read.Value is not { Row: { } row, Record: { } record, Version: { } version, Participant: { } participant })
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.UpdateTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()));

        var changed = change(record);
        if (changed.IsFailure) return changed.ToNewResult<TImplementationConfiguration>();

        var admitted = Admitted(record);
        if (admitted.IsFailure) return admitted.ToNewResult<TImplementationConfiguration>();

        var domainContainer = unit.Container(PathName, _commands.TableName);
        if (domainContainer.IsFailure) return domainContainer.ToNewResult<TImplementationConfiguration>();

        var keys = await DomainRowFields(id, unit, ct).ConfigureAwait(false);
        if (keys.IsFailure) return keys.ToNewResult<TImplementationConfiguration>();
        if (keys.Value is not { } domainKeys) return GenericResult<TImplementationConfiguration>.Failure(ChangedWhileRead(id));

        // Claimed before the version is superseded, as every write of an existing member is (FDW-9487, see ClaimMember).
        var claimed = await ClaimMember(row, domainKeys, unit, ct).ConfigureAwait(false);
        if (claimed.IsFailure) return claimed.ToNewResult<TImplementationConfiguration>();

        // The version goes first, as a write of its own: when it is no longer current, nothing is inserted, so no unique index is reached.
        // The save after it finds no current row to close and writes the new version.
        var retired = await participant.SupersedeVersion(domainContainer.Value!, domainKeys, version, unit, ct).ConfigureAwait(false);
        if (retired.IsFailure) return retired.ToNewResult<TImplementationConfiguration>();

        // Under the name the change left on the record, which reading stamped from the row: a change of the name is a rename, never dropped (FDW-9987).
        var saved = await WriteMember(
            record, row.Domain, record.Implementation, record.Name, mayCreate: false, mayReplace: true, unit, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<TImplementationConfiguration>()
            : GenericResult<TImplementationConfiguration>.Success(record);
    }

    // A member as the store holds it, read in the unit. Every part is null when there is no such member, which only the first read decides.
    private async Task<IGenericResult<(TDomain? Row, TImplementationConfiguration? Record, IReadOnlyDictionary<string, object?>? Version,
        IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>> ReadMember(
        Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        // Only the provider is kept from this read. Its domain row was read before the version, so nothing from it may reach a write.
        var holder = await Holder(id, unit, ct).ConfigureAwait(false);
        if (holder.IsFailure) return MemberNotRead(holder);
        if (holder.Value.Participant is not { } participant) return NoMember();

        var version = await participant.ReadVersion(id, unit, ct).ConfigureAwait(false);
        if (version.IsFailure) return MemberNotRead(version);

        // After the version: a domain row read before it could hold an old value beside the new version, and pass the check.
        var current = await StoredDomainRow(id, unit, ct).ConfigureAwait(false);
        if (current.IsFailure) return MemberNotRead(current);

        // The member was there when this began, so a part missing now was replaced or removed by another change. It is not "not found": these
        // reads take no lock that lasts, and one that joins the two tables finds no row when a change commits between reading them.
        if (version.Value is not { } read || current.Value is not { } row)
            return MemberNotRead(GenericResult.Failure(ChangedWhileRead(id)));

        var record = await StoredRecord(id, row, participant, unit, ct).ConfigureAwait(false);
        return record.IsFailure
            ? MemberNotRead(record)
            : GenericResult<(TDomain?, TImplementationConfiguration?, IReadOnlyDictionary<string, object?>?,
                IConfigurationVersionParticipant<TImplementationConfiguration>?)>.Success((row, record.Value, read, participant));
    }

    // The member's record as stored, with what its domain row holds. The member was there when its domain row was read, so a record that is
    // missing now was replaced or removed by another change.
    private async Task<IGenericResult<TImplementationConfiguration>> StoredRecord(
        Guid id, TDomain row, IConfigurationVersionParticipant<TImplementationConfiguration> participant, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var record = await participant.ReadStored(id, unit, ct).ConfigureAwait(false);
        if (record.IsFailure) return record.ToNewResult<TImplementationConfiguration>();
        if (record.Value is not { } found) return GenericResult<TImplementationConfiguration>.Failure(ChangedWhileRead(id));

        return await ComposeStored(row, found, ct).ConfigureAwait(false);
    }

    // A record read in a unit, with what its domain row holds.
    private Task<IGenericResult<TImplementationConfiguration>> ComposeStored(TDomain row, TImplementationConfiguration found, CancellationToken ct)
        => Compose(
            row,
            _ => Task.FromResult(GenericResult<TImplementationConfiguration>.Success(found)),
            ConfigurationLevels.RecordOnly, null, ConfigurationReadOptions.Whole, ct, attachTrees: false);

    // A member's domain row and the implementation provider that holds its record; both null when there is no such member.
    private async Task<IGenericResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>> Holder(
        Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (FillsRecordsFromElsewhere)
            return GenericResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>.Failure(
                DefaultConfigurationProviderLog.StoredReadNotSupported(_logger, typeof(TImplementationConfiguration).Name));

        var row = await StoredDomainRow(id, unit, ct).ConfigureAwait(false);
        if (row.IsFailure) return row.ToNewResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>();
        if (row.Value is not { } held) return GenericResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>.Success((null, null));

        var reader = StoredReader(held);
        return reader.IsSuccess
            ? GenericResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>.Success((held, reader.Value))
            : reader.ToNewResult<(TDomain? Row, IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)>();
    }

    // A provider that fills or prepares its records from other stores: a record read in a unit is not the whole record there.
    private bool FillsRecordsFromElsewhere
        => this is IConfigurationReadObserver<TImplementationConfiguration>
            or IConfigurationOwnText<TImplementationConfiguration>
            or IConfigurationWritePreparer<TImplementationConfiguration>;

    // The implementation provider that reads a member's stored record in a unit, refused when a record read there would not be whole.
    private IGenericResult<IConfigurationVersionParticipant<TImplementationConfiguration>> StoredReader(TDomain row)
    {
        var provider = Provider(row);
        if (provider.IsFailure) return provider.ToNewResult<IConfigurationVersionParticipant<TImplementationConfiguration>>();

        return !FillsRecordsFromElsewhere && provider.Value is IConfigurationVersionParticipant<TImplementationConfiguration> participant
            ? GenericResult<IConfigurationVersionParticipant<TImplementationConfiguration>>.Success(participant)
            : GenericResult<IConfigurationVersionParticipant<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.StoredReadNotSupported(_logger, typeof(TImplementationConfiguration).Name));
    }

    private IGenericMessage ChangedWhileRead(Guid id)
        => DefaultConfigurationProviderLog.ChangedWhileRead(_logger, typeof(TImplementationConfiguration).Name, id.ToString());

    private async Task<IGenericResult<TDomain?>> StoredDomainRow(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var rows = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        return rows.IsFailure ? rows.ToNewResult<TDomain?>() : OnlyRow(rows.Value, id.ToString());
    }

    private static IGenericResult<(TDomain? Row, TImplementationConfiguration? Record, IReadOnlyDictionary<string, object?>? Version,
        IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)> MemberNotRead(IGenericResult failure)
        => failure.ToNewResult<(TDomain?, TImplementationConfiguration?, IReadOnlyDictionary<string, object?>?,
            IConfigurationVersionParticipant<TImplementationConfiguration>?)>();

    private static IGenericResult<(TDomain? Row, TImplementationConfiguration? Record, IReadOnlyDictionary<string, object?>? Version,
        IConfigurationVersionParticipant<TImplementationConfiguration>? Participant)> NoMember()
        => GenericResult<(TDomain?, TImplementationConfiguration?, IReadOnlyDictionary<string, object?>?,
            IConfigurationVersionParticipant<TImplementationConfiguration>?)>.Success((null, default, null, null));

    /// <summary>Opens a unit of work over this provider's store, for an operation of several records.</summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The open unit, which the caller commits or rolls back.</returns>
    protected async Task<IGenericResult<ConfigurationWriteScope>> BeginWriteScope(CancellationToken ct = default)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        return gateway.IsSuccess && gateway.Value is { } resolved
            ? await ConfigurationWriteScope.Begin(resolved, DataStoreName, _logger, ct).ConfigureAwait(false)
            : gateway.ToNewResult<ConfigurationWriteScope>();
    }

    /// <summary>Reads the domain row a delete addresses, if it is still there.</summary>
    private async Task<IGenericResult<TDomain?>> ResolveRowForDelete(
        Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        // On the unit for the same reason the save's lookup is -- see Save.
        var rows = await unit.Read<IEnumerable<TDomain>>(
            _commands.Get(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        if (!rows.IsSuccess) return rows.ToNewResult<TDomain?>();

        if (rows.Value?.FirstOrDefault() is not { } row)
        {
            DefaultConfigurationProviderLog.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString());
            return GenericResult<TDomain?>.Success(null);
        }

        return GenericResult<TDomain?>.Success(row);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Delete(string name, CancellationToken ct = default)
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure) return gateway.ToNewResult<TImplementationConfiguration>();

        // A delete by name under a system context targets the writing tenant's own member of the name, never a shared one or another tenant's (FDW-10867).
        var byName = gateway.Value!.SystemContextTenant is { } tenant && _commands.TableCarriesTenant
            ? _commands.GetInTenant(DataStoreName, PathName, name, tenant)
            : _commands.Get(DataStoreName, PathName, name);
        var rows = await gateway.Value!.Execute<IEnumerable<TDomain>>(byName, Target, ct).ConfigureAwait(false);
        if (!rows.IsSuccess) return rows.ToNewResult<TImplementationConfiguration>();
        var single = OnlyRow(rows.Value, name);
        if (single.IsFailure) return single;
        if (single.Value is not { } row)
        {
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.DeleteTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, name));
        }

        return await Delete(row.Id, ct).ConfigureAwait(false);
    }

    // ── the erased surface ──────────────────────────────────────────────────
    // Explicit only where the erased contract and the typed one share a signature but not a return
    // type. Everything else on the two contracts is satisfied by one public method.

    async Task<IGenericResult<IImplementationConfiguration>> IDomainConfigurationProvider.Get(
        string name, CancellationToken ct)
    {
        var found = await Get(name, ct).ConfigureAwait(false);
        return found.IsSuccess
            ? GenericResult<IImplementationConfiguration>.Success(found.Value!)
            : found.ToNewResult<IImplementationConfiguration>();
    }

    async Task<IGenericResult<IImplementationConfiguration>> IDomainConfigurationProvider.Get(
        Guid id, CancellationToken ct)
    {
        var found = await Get(id, ct).ConfigureAwait(false);
        return found.IsSuccess
            ? GenericResult<IImplementationConfiguration>.Success(found.Value!)
            : found.ToNewResult<IImplementationConfiguration>();
    }

    async Task<IGenericResult> IDomainConfigurationProvider.Save(
        IImplementationConfiguration implementationConfiguration,
        string domain, string implementationName, string name, CancellationToken ct)
        => implementationConfiguration is TImplementationConfiguration typed
            ? await Save(typed, domain, implementationName, name, ct).ConfigureAwait(false)
            : GenericResult.Failure(
                DefaultConfigurationProviderLog.UntypedSaveTypeMismatch(
                    _logger,
                    typeof(TImplementationConfiguration).Name,
                    implementationConfiguration?.GetType().Name ?? LogPlaceholders.Null));

    async Task<IGenericResult> IDomainConfigurationProvider.Update(
        IImplementationConfiguration implementationConfiguration,
        string domain, string implementationName, string name, CancellationToken ct)
        => implementationConfiguration is TImplementationConfiguration typed
            ? await Update(typed, domain, implementationName, name, ct).ConfigureAwait(false)
            : GenericResult.Failure(
                DefaultConfigurationProviderLog.UntypedSaveTypeMismatch(
                    _logger,
                    typeof(TImplementationConfiguration).Name,
                    implementationConfiguration?.GetType().Name ?? LogPlaceholders.Null));

    private DataStoreTarget Target => new(DataStoreName, PathName, _commands.TableName);
}
