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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IFilterNode>>> Matching(
        string keyField, string descriptionType, IReadOnlyList<string> containedTypes, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var reach = await Reach(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } reached)
            return reach.PassUp<IReadOnlyList<IFilterNode>>();

        var searched = new List<(string ThingColumn, IReadOnlyList<string> Types)>();
        if (reached.OwnDescription)
            searched.Add((nameof(DescriptionDomainConfiguration.ThingId), [descriptionType]));
        if (reached.ContainedDescriptions && containedTypes.Count > 0)
            searched.Add((nameof(DescriptionDomainConfiguration.OwnerId), containedTypes));
        if (searched.Count == 0)
            return Result<IReadOnlyList<IFilterNode>>.Succeeded([]);

        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (!comparison.HasSucceeded(out var comparisonValue) || comparisonValue is not { } compared)
            return comparison.PassUp<IReadOnlyList<IFilterNode>>();

        DescriptionsLog<DescriptionQueries>.Searching(_logger, descriptionType, containedTypes.Count, reached.Name);
        return Result<IReadOnlyList<IFilterNode>>.Succeeded([.. searched.Select(found => Describing(keyField, found.ThingColumn, found.Types, compared))]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IFilterNode>>> MatchingWithRows(
        string keyField, string descriptionType, IReadOnlyList<DescribedRows> contained, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var reach = await Reach(cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } reached)
            return reach.PassUp<IReadOnlyList<IFilterNode>>();

        IReadOnlyList<DescribedRows> through = reached.ContainedDescriptions ? contained : [];
        if (!reached.OwnDescription && through.Count == 0)
            return Result<IReadOnlyList<IFilterNode>>.Succeeded([]);

        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (!comparison.HasSucceeded(out var comparisonValue) || comparisonValue is not { } compared)
            return comparison.PassUp<IReadOnlyList<IFilterNode>>();

        var nodes = new List<IFilterNode>();
        if (reached.OwnDescription)
            nodes.Add(Describing(keyField, nameof(DescriptionDomainConfiguration.ThingId), [descriptionType], compared));
        nodes.AddRange(through.Select(rows => Containing(rows, compared)));

        DescriptionsLog<DescriptionQueries>.Searching(_logger, descriptionType, through.Count, reached.Name);
        return Result<IReadOnlyList<IFilterNode>>.Succeeded(nodes);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IFilterNode>> Describing(string keyField, string descriptionType, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var comparison = await Comparison(search, cancellationToken).ConfigureAwait(false);
        if (!comparison.HasSucceeded(out var comparisonValue) || comparisonValue is not { } compared)
            return comparison.PassUp<IFilterNode>();

        DescriptionsLog<DescriptionQueries>.Describing(_logger, descriptionType, search.Match.Name);
        return Result<IFilterNode>.Succeeded(Describing(keyField, nameof(DescriptionDomainConfiguration.ThingId), [descriptionType], compared));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IJoinExpression>> OwnText(string descriptionType, string keyField, CancellationToken cancellationToken = default)
    {
        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag)
            return language.PassUp<IJoinExpression>();

        return Result<IJoinExpression>.Succeeded(new JoinExpression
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> OwnTexts(
        string descriptionType, IReadOnlyCollection<Guid> thingIds, CancellationToken cancellationToken = default)
    {
        var read = await _reader.ReadMany(descriptionType, DescriptionTextSubType.OptionName, thingIds, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } entries
            ? read.PassUp<IReadOnlyDictionary<Guid, string>>()
            : Result<IReadOnlyDictionary<Guid, string>>.Succeeded(entries.ToDictionary(entry => entry.Key, entry => entry.Value.Text));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Take(
        IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take, CancellationToken cancellationToken = default)
    {
        if (join.Gathered is not { } gathered || !row.TryGetValue(gathered.CountColumn, out var counted))
            return Missing(descriptionType, thingId, join.Gathered?.CountColumn ?? string.Empty);

        // A left join with nothing to gather answers a row whose gathered columns hold nothing: the thing has no description.
        if (counted is null or DBNull)
            return Result.Succeeded();

        var numbered = await Numbered(row, gathered, Number(counted), descriptionType, thingId, cancellationToken).ConfigureAwait(false);
        if (!numbered.IsSuccess)
            return numbered;

        if (!row.TryGetValue(gathered.TextColumn, out var gatheredText) || gatheredText is not string text)
            return Missing(descriptionType, thingId, gathered.TextColumn);

        take(text);
        return Result.Succeeded();
    }

    // Parts are a text only when they are numbered 1 to their count, each once.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Numbered(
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
            : Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result DeclaredBeside(string dataStoreName, string containerName)
    {
        var gateway = _gateways.Get(dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        var containers = gatewayValue!.DataStores
            .Where(store => string.Equals(store.Name, dataStoreName, StringComparison.Ordinal))
            .SelectMany(store => store.Paths)
            .SelectMany(path => path.Containers)
            .Select(container => container.Name)
            .ToList();
        if (!containers.Contains(containerName, StringComparer.Ordinal))
            return Result.Succeeded();

        var declared = containers.Count(name => string.Equals(name, _container, StringComparison.Ordinal));
        return declared == 1
            ? Result.Succeeded()
            : Failure.From(DescriptionsLog<DescriptionQueries>.ContainerNotDeclared(_logger, dataStoreName, containerName, _container, declared));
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Compared>> Comparison(DomainSearch search, CancellationToken cancellationToken)
    {
        var match = search.Match;
        var wholeText = !match.IsPatternMatch && string.Equals(match.SqlOperator, "=", StringComparison.Ordinal);
        if (!wholeText && !(match.IsPatternMatch && match.MatchesAnythingAfter))
        {
            return Failure.From(DescriptionsResultCodes.ByName("DescriptionSearchUnsupported"), _logger, ResultDetails.Create("match", match.Name));
        }

        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        return !language.HasSucceeded(out var languageValue) || languageValue is not { } tag
            ? language.PassUp<Compared>()
            : Result<Compared>.Succeeded(new Compared(search, tag, wholeText || !match.MatchesAnythingBefore, wholeText));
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDescriptionSearchReach>> Reach(CancellationToken cancellationToken)
    {
        const string name = SettingDefinitions.DescriptionSearchReach;
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var settings = Settings(scope.ServiceProvider);
            if (!settings.HasSucceeded(out var settingsValue) || settingsValue is not { } inherited)
                return settings.PassUp<IDescriptionSearchReach>();

            var level = _authentication.Current?.ActiveTenantId is { } tenant ? SettingScope.ForTenant(tenant) : SettingScope.ForPlatform();
            var read = await inherited.InForce(level, [name], cancellationToken).ConfigureAwait(false);
            if (read.IsCancelled) return read.PassUp<IDescriptionSearchReach>();

            if (!read.HasSucceeded(out var readValue))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return read.Caused(DescriptionsLog<DescriptionQueries>.SearchReachUnread(_logger, name, read.FailureReason().Message)).WithoutValue()
                    .PassUp<IDescriptionSearchReach>();
            }

            if (readValue is not { } inForce)
                return read.PassUp<IDescriptionSearchReach>();

            if (inForce.Count > 0)
                return Chosen(inForce[0].Value);

            var declared = DeclaredSetting.Name(_declaring, name, _logger);
            return !declared.HasSucceeded(out var declaredValue) || declaredValue is null ? declared.PassUp<IDescriptionSearchReach>() : Chosen(declaredValue);
        }
    }

    // The scope's settings service. It is built on IOrganizationScope, which the authorization service type registers: on a host without it the container's refusal is
    // answered as a coded failure of the search.
    [ServiceLocatorAllowed("The settings service is scoped, and resolved from the scope the reach is read in")]
    [ReturnsResultCodes(61402)]
    private Result<IInheritedSettings> Settings(IServiceProvider services)
    {
        try
        {
            return Result<IInheritedSettings>.Succeeded(services.GetRequiredService<IInheritedSettings>());
        }
        catch (InvalidOperationException ex)
        {
            return Failure.From(DescriptionsLog<DescriptionQueries>.SearchReachServiceUnavailable(_logger, ex, SettingDefinitions.DescriptionSearchReach, ex.Message));
        }
    }

    [ReturnsResultCodes(61401)]
    private Result<IDescriptionSearchReach> Chosen(string value)
    {
        var reach = DescriptionSearchReaches.ByName(value);
        return ReferenceEquals(reach, DescriptionSearchReaches.NotFound)
            ? Failure.From(DescriptionsLog<DescriptionQueries>.SearchReachUnknown(
                _logger, SettingDefinitions.DescriptionSearchReach, value, string.Join(", ", DescriptionSearchReaches.All().Select(option => option.Name))))
            : Result<IDescriptionSearchReach>.Succeeded(reach);
    }

    [ReturnsResultCodes(91401)]
    private Result Missing(string type, Guid thingId, string column) =>
        Failure.From(DescriptionsResultCodes.ByName("DescriptionGatheredColumnMissing"), _logger, ResultDetails.Create("type", type, "thingId", thingId.ToString("D")).With("column", column));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Broken(string type, Guid thingId, string ordinals, CancellationToken cancellationToken)
    {
        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag)
            return language.PassUp();

        return Failure.From(DescriptionsResultCodes.ByName("DescriptionPartsBroken"), _logger, ResultDetails.Create("type", type, "thingId", thingId.ToString("D"), "language", tag).With("ordinals", ordinals));
    }

    // A search a description can answer: the text, the language of today and whether only a first part, or a whole text of one part, answers it.
    private sealed record Compared(DomainSearch Search, string Language, bool FirstPartOnly, bool WholeText);
}
