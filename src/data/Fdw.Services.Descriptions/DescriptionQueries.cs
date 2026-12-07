using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Descriptions.Configuration;
using Fdw.Services.Descriptions.Logging;
using Fdw.Services.Descriptions.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Descriptions;

/// <summary>
/// The query parts over the descriptions table that let a domain list search its things' descriptions and read each thing's own with its row (FDW-8143).
/// </summary>
public sealed class DescriptionQueries : IDescriptionQueries
{
    private const string CurrentColumn = "IsCurrent";
    private const string DeletedColumn = "IsDeleted";
    private const string IdColumn = "Id";
    private const string OwnTextAlias = "OwnDescription";
    private const int FirstPart = 1;

    private readonly IDescriptionWriter _descriptions;
    private readonly IDescriptionReader _reader;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IServiceScopeFactory _scopes;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ITypeOption _declaring;
    private readonly string _container;
    private readonly ILogger<DescriptionQueries> _logger;

    /// <summary>Initializes a new instance of the <see cref="DescriptionQueries"/> class.</summary>
    /// <param name="descriptions">States the language of today.</param>
    /// <param name="reader">Reads the descriptions of things whose rows were read without them.</param>
    /// <param name="gateways">States what a data store declares.</param>
    /// <param name="scopes">Makes the scope each read of the search reach setting runs in.</param>
    /// <param name="authentication">States the caller's tenant.</param>
    /// <param name="declaring">The service type that declares the search reach a server states none of.</param>
    /// <param name="container">The container the descriptions are in.</param>
    /// <param name="logger">The logger.</param>
    public DescriptionQueries(
        IDescriptionWriter descriptions,
        IDescriptionReader reader,
        IConfigurationGatewayProvider gateways,
        IServiceScopeFactory scopes,
        IAuthenticationContextAccessor authentication,
        ITypeOption declaring,
        string container,
        ILogger<DescriptionQueries>? logger = null)
    {
        _descriptions = descriptions;
        _reader = reader;
        _gateways = gateways;
        _scopes = scopes;
        _authentication = authentication;
        _declaring = declaring;
        _container = container;
        _logger = logger ?? NullLogger<DescriptionQueries>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IFilterNode>>> Matching(
        string keyField, string descriptionType, IReadOnlyList<string> containedTypes, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var reach = await Reach(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure || reach.Value is not { } reached)
            return reach.ToNewResult<IReadOnlyList<IFilterNode>>();

        var searched = new List<(string ThingColumn, IReadOnlyList<string> Types)>();
        if (reached.OwnDescription)
            searched.Add((nameof(DescriptionDomainConfiguration.ThingId), [descriptionType]));
        if (reached.ContainedDescriptions && containedTypes.Count > 0)
            searched.Add((nameof(DescriptionDomainConfiguration.OwnerId), containedTypes));
        if (searched.Count == 0)
            return GenericResult<IReadOnlyList<IFilterNode>>.Success([]);

        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (comparison.IsFailure || comparison.Value is not { } compared)
            return comparison.ToNewResult<IReadOnlyList<IFilterNode>>();

        DescriptionsLog.Searching(_logger, descriptionType, containedTypes.Count, reached.Name);
        return GenericResult<IReadOnlyList<IFilterNode>>.Success(
            [.. searched.Select(found => Describing(keyField, found.ThingColumn, found.Types, compared))]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IFilterNode>>> MatchingWithRows(
        string keyField, string descriptionType, IReadOnlyList<DescribedRows> contained, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var reach = await Reach(cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure || reach.Value is not { } reached)
            return reach.ToNewResult<IReadOnlyList<IFilterNode>>();

        IReadOnlyList<DescribedRows> through = reached.ContainedDescriptions ? contained : [];
        if (!reached.OwnDescription && through.Count == 0)
            return GenericResult<IReadOnlyList<IFilterNode>>.Success([]);

        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (comparison.IsFailure || comparison.Value is not { } compared)
            return comparison.ToNewResult<IReadOnlyList<IFilterNode>>();

        var nodes = new List<IFilterNode>();
        if (reached.OwnDescription)
            nodes.Add(Describing(keyField, nameof(DescriptionDomainConfiguration.ThingId), [descriptionType], compared));
        nodes.AddRange(through.Select(rows => Containing(rows, compared)));

        DescriptionsLog.Searching(_logger, descriptionType, through.Count, reached.Name);
        return GenericResult<IReadOnlyList<IFilterNode>>.Success(nodes);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IFilterNode>> Describing(string keyField, string descriptionType, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (comparison.IsFailure || comparison.Value is not { } compared)
            return comparison.ToNewResult<IFilterNode>();

        DescriptionsLog.Describing(_logger, descriptionType, search.Match.Name);
        return GenericResult<IFilterNode>.Success(
            Describing(keyField, nameof(DescriptionDomainConfiguration.ThingId), [descriptionType], compared));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IJoinExpression>> OwnText(string descriptionType, string keyField, CancellationToken cancellationToken = default)
    {
        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (language.IsFailure || language.Value is not { } tag)
            return language.ToNewResult<IJoinExpression>();

        return GenericResult<IJoinExpression>.Success(new JoinExpression
        {
            TargetContainerName = _container,
            JoinType = "Left",
            JoinConditions = [(keyField, nameof(DescriptionDomainConfiguration.ThingId))],
            Gathered = new GatheredRows
            {
                Alias = OwnTextAlias,
                Filter = All([.. Current(tag), Equal(nameof(DescriptionDomainConfiguration.DescriptionType), descriptionType)]),
                OrderField = nameof(DescriptionDomainConfiguration.Ordinal),
                TextField = nameof(DescriptionDomainConfiguration.Text),
            },
        });
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyDictionary<Guid, string>>> OwnTexts(
        string descriptionType, IReadOnlyCollection<Guid> thingIds, CancellationToken cancellationToken = default)
    {
        var read = await _reader.ReadMany(descriptionType, DescriptionTextSubType.OptionName, thingIds, cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } entries
            ? read.ToNewResult<IReadOnlyDictionary<Guid, string>>()
            : GenericResult<IReadOnlyDictionary<Guid, string>>.Success(entries.ToDictionary(entry => entry.Key, entry => entry.Value.Text));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Take(
        IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take, CancellationToken cancellationToken = default)
    {
        if (join.Gathered is not { } gathered || !row.TryGetValue(gathered.CountColumn, out var counted))
            return Missing(descriptionType, thingId, join.Gathered?.CountColumn ?? string.Empty);

        // A left join with nothing to gather answers a row whose gathered columns hold nothing: the thing has no description.
        if (counted is null or DBNull)
            return GenericResult.Success();

        var numbered = await Numbered(row, gathered, Number(counted), descriptionType, thingId, cancellationToken).ConfigureAwait(false);
        if (numbered.IsFailure)
            return numbered;

        if (!row.TryGetValue(gathered.TextColumn, out var gatheredText) || gatheredText is not string text)
            return Missing(descriptionType, thingId, gathered.TextColumn);

        take(text);
        return GenericResult.Success();
    }

    // Parts are a text only when they are numbered 1 to their count, each once.
    private async Task<IGenericResult> Numbered(
        IReadOnlyDictionary<string, object?> row, IGatheredRows gathered, long parts, string descriptionType, Guid thingId, CancellationToken cancellationToken)
    {
        if (!row.TryGetValue(gathered.DistinctColumn, out var distinct) || distinct is null
            || !row.TryGetValue(gathered.FirstColumn, out var first) || first is null
            || !row.TryGetValue(gathered.LastColumn, out var last) || last is null)
        {
            return Missing(descriptionType, thingId, gathered.DistinctColumn);
        }

        return Number(first) != FirstPart || Number(distinct) != parts || Number(last) != parts
            ? await Broken(descriptionType, thingId, $"{parts} part(s), {Number(distinct)} distinct, from {Number(first)} to {Number(last)}", cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
    }

    /// <inheritdoc />
    public IGenericResult DeclaredBeside(string dataStoreName, string containerName)
    {
        var gateway = _gateways.Get(dataStoreName);
        if (gateway.IsFailure)
            return gateway;

        var containers = gateway.Value!.DataStores
            .Where(store => string.Equals(store.Name, dataStoreName, StringComparison.Ordinal))
            .SelectMany(store => store.Paths)
            .SelectMany(path => path.Containers)
            .Select(container => container.Name)
            .ToList();
        if (!containers.Contains(containerName, StringComparer.Ordinal))
            return GenericResult.Success();

        var declared = containers.Count(name => string.Equals(name, _container, StringComparison.Ordinal));
        return declared == 1
            ? GenericResult.Success()
            : GenericResult.Failure(DescriptionsLog.ContainerNotDeclared(_logger, dataStoreName, containerName, _container, declared));
    }

    private static long Number(object value) => Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static FilterCondition Equal(string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static FilterGroup All(IReadOnlyList<IFilterNode> nodes) => new() { Operator = LogicalOperator.And, Nodes = [.. nodes] };

    // The rows that are a description's text of today.
    private static List<IFilterNode> Current(string language) =>
    [
        Equal(nameof(DescriptionDomainConfiguration.DescriptionSubType), DescriptionTextSubType.OptionName),
        Equal(nameof(DescriptionDomainConfiguration.Language), language),
        Equal(CurrentColumn, true),
        Equal(DeletedColumn, false),
    ];

    // A part holds a piece of a text, so a part answers "contains" and, when it is the first, "starts with"; the whole text only when no part follows it.
    private async Task<IGenericResult<Compared>> Comparison(DomainSearch search, CancellationToken cancellationToken)
    {
        var match = search.Match;
        var wholeText = !match.IsPatternMatch && string.Equals(match.SqlOperator, "=", StringComparison.Ordinal);
        if (!wholeText && !(match.IsPatternMatch && match.MatchesAnythingAfter))
        {
            return GenericResult<Compared>.Failure(
                DescriptionsResultCodes.ByName("DescriptionSearchUnsupported"), _logger, ResultDetails.Create("match", match.Name));
        }

        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        return language.IsFailure || language.Value is not { } tag
            ? language.ToNewResult<Compared>()
            : GenericResult<Compared>.Success(new Compared(search, tag, wholeText || !match.MatchesAnythingBefore, wholeText));
    }

    private RelatedRowsFilter Describing(string keyField, string thingColumn, IReadOnlyList<string> types, Compared compared)
    {
        var nodes = Current(compared.Language);
        nodes.Add(new FilterCondition
        {
            PropertyName = nameof(DescriptionDomainConfiguration.DescriptionType),
            Operator = FilterOperators.ByName("In"),
            Value = types.Cast<object?>().ToList(),
        });
        nodes.Add(new FilterCondition
        {
            PropertyName = nameof(DescriptionDomainConfiguration.Text), Operator = compared.Search.Match, Value = compared.Search.Text,
        });
        if (compared.FirstPartOnly)
            nodes.Add(Equal(nameof(DescriptionDomainConfiguration.Ordinal), FirstPart));
        if (compared.WholeText)
            nodes.Add(NoFurtherPart(compared.Language));

        return new RelatedRowsFilter { TargetContainerName = _container, KeyConditions = [(keyField, thingColumn)], TargetFilter = All(nodes) };
    }

    // A current row the record contains whose own description says the text.
    private RelatedRowsFilter Containing(DescribedRows rows, Compared compared) => new()
    {
        TargetContainerName = rows.ContainerName,
        KeyConditions = [(rows.ThingKeyField, rows.RowKeyField)],
        TargetFilter = All(
        [
            Equal(CurrentColumn, true),
            Equal(DeletedColumn, false),
            Describing(IdColumn, nameof(DescriptionDomainConfiguration.ThingId), [rows.DescriptionType], compared),
        ]),
    };

    // No second part of the same description: the first part is the whole text.
    private RelatedRowsFilter NoFurtherPart(string language) => new()
    {
        TargetContainerName = _container,
        Negated = true,
        KeyConditions =
        [
            (nameof(DescriptionDomainConfiguration.ThingId), nameof(DescriptionDomainConfiguration.ThingId)),
            (nameof(DescriptionDomainConfiguration.DescriptionType), nameof(DescriptionDomainConfiguration.DescriptionType)),
        ],
        TargetFilter = All([.. Current(language), Equal(nameof(DescriptionDomainConfiguration.Ordinal), FirstPart + 1)]),
    };

    // The reach in force for the caller's tenant. A read that fails fails the search; only a read that finds none stated takes the declared value.
    [ServiceLocatorAllowed("The reach is read by a scoped settings service, and this singleton reads it in a scope of its own")]
    private async Task<IGenericResult<IDescriptionSearchReach>> Reach(CancellationToken cancellationToken)
    {
        const string name = SettingDefinitions.DescriptionSearchReach;
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var settings = Settings(scope.ServiceProvider);
            if (settings.IsFailure || settings.Value is not { } inherited)
                return settings.ToNewResult<IDescriptionSearchReach>();

            var level = _authentication.Current?.ActiveTenantId is { } tenant ? SettingScope.ForTenant(tenant) : SettingScope.ForPlatform();
            var read = await inherited.InForce(level, [name], cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return GenericResult.Caused(read, DescriptionsLog.SearchReachUnread(_logger, name, read.FailureReason().Message))
                    .ToNewResult<IDescriptionSearchReach>();
            }

            if (read.Value is not { } inForce)
                return read.ToNewResult<IDescriptionSearchReach>();

            if (inForce.Count > 0)
                return Chosen(inForce[0].Value);

            var declared = DeclaredSetting.Name(_declaring, name, _logger);
            return !declared.IsSuccess || declared.Value is null ? declared.ToNewResult<IDescriptionSearchReach>() : Chosen(declared.Value);
        }
    }

    // The scope's settings service. It is built on IOrganizationScope, which the authorization service type registers: on a host without it the container's refusal is
    // answered as a coded failure of the search.
    [ServiceLocatorAllowed("The settings service is scoped, and resolved from the scope the reach is read in")]
    private IGenericResult<IInheritedSettings> Settings(IServiceProvider services)
    {
        try
        {
            return GenericResult<IInheritedSettings>.Success(services.GetRequiredService<IInheritedSettings>());
        }
        catch (InvalidOperationException ex)
        {
            return GenericResult<IInheritedSettings>.Failure(
                DescriptionsLog.SearchReachServiceUnavailable(_logger, ex, SettingDefinitions.DescriptionSearchReach, ex.Message));
        }
    }

    private IGenericResult<IDescriptionSearchReach> Chosen(string value)
    {
        var reach = DescriptionSearchReaches.ByName(value);
        return ReferenceEquals(reach, DescriptionSearchReaches.NotFound)
            ? GenericResult<IDescriptionSearchReach>.Failure(DescriptionsLog.SearchReachUnknown(
                _logger, SettingDefinitions.DescriptionSearchReach, value, string.Join(", ", DescriptionSearchReaches.All().Select(option => option.Name))))
            : GenericResult<IDescriptionSearchReach>.Success(reach);
    }

    private IGenericResult Missing(string type, Guid thingId, string column) =>
        GenericResult.Failure(
            DescriptionsResultCodes.ByName("DescriptionGatheredColumnMissing"), _logger,
            ResultDetails.Create("type", type, "thingId", thingId.ToString("D")).With("column", column));

    private async Task<IGenericResult> Broken(string type, Guid thingId, string ordinals, CancellationToken cancellationToken)
    {
        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (language.IsFailure || language.Value is not { } tag)
            return language;

        return GenericResult.Failure(
            DescriptionsResultCodes.ByName("DescriptionPartsBroken"), _logger,
            ResultDetails.Create("type", type, "thingId", thingId.ToString("D"), "language", tag).With("ordinals", ordinals));
    }

    // A search a description can answer: the text, the language of today and whether only a first part, or a whole text of one part, answers it.
    private sealed record Compared(DomainSearch Search, string Language, bool FirstPartOnly, bool WholeText);
}
