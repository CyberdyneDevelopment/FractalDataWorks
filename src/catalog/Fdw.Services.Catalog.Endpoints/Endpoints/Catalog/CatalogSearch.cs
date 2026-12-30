using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Calculations;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// Finds the named things of the catalog by name or description (FDW-1681): one search over data sets and their fields, data stores
/// with their paths, containers and fields, calculations, transformations, pipelines and glossary terms.
/// </summary>
/// <remarks>
/// <para>
/// A kind with few members (data sets, stores, paths, containers, calculations, transformations, pipelines) is read whole and ranked here.
/// A kind that can have very many (the fields of data sets and of containers, the glossary terms) is an <see cref="IRankedSearch"/>: the
/// store returns its closest <c>skip + take</c> matches in order and counts the rest, so the cost of a page does not grow with the
/// catalog. The page is chosen from the two by <see cref="SearchRank"/>, then kind, then name, and only the fields of that page are
/// asked where they sit.
/// </para>
/// <para>
/// Each kind is read as the caller, so a thing the caller may not see is not found and not counted. A read that fails fails the search: a
/// kind is never left out of an answer that claims to have searched it. A field whose parent the caller cannot read is left out of the
/// page after the page was chosen, so a page can hold a little fewer than <c>take</c> while <c>hasMore</c> is true.
/// </para>
/// </remarks>
internal sealed class CatalogSearch
{
    // The kinds that are searched at the store, a page's worth at a time.
    private static readonly string[] RankedKinds = [CatalogKinds.DataSetField, CatalogKinds.ContainerField, CatalogKinds.GlossaryTerm];

    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataStoreProvider _dataStores;
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly ICalculationConfigurationProvider _calculations;
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly Dictionary<string, IRankedSearch> _searches;
    private readonly ILogger<SearchCatalogEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="CatalogSearch"/> class.</summary>
    /// <param name="dataSets">Supplies the data sets.</param>
    /// <param name="dataStores">Supplies the data stores with their paths and containers.</param>
    /// <param name="pipelines">Supplies the pipelines.</param>
    /// <param name="calculations">Supplies the calculations.</param>
    /// <param name="transformations">Supplies the transformations.</param>
    /// <param name="searches">The searches of the kinds found at the store, one for each kind.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentException">Two searches serve one kind, or a search serves something that is not a catalog kind.</exception>
    internal CatalogSearch(
        IDataSetConfigurationProvider dataSets,
        IDataStoreProvider dataStores,
        IPipelineConfigurationProvider pipelines,
        ICalculationConfigurationProvider calculations,
        ITransformationConfigurationProvider transformations,
        IEnumerable<IRankedSearch> searches,
        ILogger<SearchCatalogEndpointBase>? logger)
    {
        _dataSets = dataSets;
        _dataStores = dataStores;
        _pipelines = pipelines;
        _calculations = calculations;
        _transformations = transformations;
        _searches = searches.ToDictionary(search => search.Kind, StringComparer.Ordinal);
        _logger = logger ?? NullLogger<SearchCatalogEndpointBase>.Instance;
        foreach (var kind in _searches.Keys.Where(kind => !RankedKinds.Contains(kind, StringComparer.Ordinal)))
        {
            throw new ArgumentException($"'{kind}' is not a kind the catalog searches at the store; they are {string.Join(", ", RankedKinds)}", nameof(searches));
        }
    }

    /// <summary>Runs a search whose request has already been checked.</summary>
    /// <param name="kinds">The kinds to search.</param>
    /// <param name="text">What to find; empty lists everything.</param>
    /// <param name="skip">How many matches to skip.</param>
    /// <param name="take">How many matches to return.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The page, or the failure of the first read that could not be answered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<CatalogSearchResponse>> Run(
        CatalogKindSet kinds, string text, int skip, int take, CancellationToken cancellationToken)
    {
        var sources = Sources(kinds, skip + take);
        if (!sources.HasSucceeded(out var sourcesValue))
        {
            return sources.PassUp<CatalogSearchResponse>();
        }

        var candidates = new List<CatalogCandidate>();
        var total = 0;
        foreach (var read in Reads(kinds))
        {
            var found = await read(cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
            {
                return found.PassUp<CatalogSearchResponse>();
            }

            foreach (var entry in foundValue!)
            {
                var rank = SearchRank.Of(entry.Name, entry.Description, text);
                if (rank != SearchRank.NoMatch)
                {
                    candidates.Add(new CatalogCandidate(rank, entry.EntityType, entry.Name, entry.Location ?? string.Empty, 0, entry, null, null));
                    total++;
                }
            }
        }

        foreach (var source in sourcesValue!)
        {
            var found = await source.Search(text, skip + take, cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
            {
                return found.PassUp<CatalogSearchResponse>();
            }

            total += foundValue!.Matches;
            candidates.AddRange(foundValue.Hits.Select((hit, order) =>
                new CatalogCandidate(hit.Rank, source.Kind, hit.Name, string.Empty, order, null, source, hit)));
        }

        var page = candidates
            .OrderBy(candidate => candidate.Rank)
            .ThenBy(candidate => CatalogKinds.IndexOf(candidate.Kind))
            .ThenBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Tie, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Order)
            .Skip(skip)
            .Take(take)
            .ToList();
        var items = await Place(page, cancellationToken).ConfigureAwait(false);
        if (!items.HasSucceeded(out var itemsValue))
        {
            return items.PassUp<CatalogSearchResponse>();
        }

        CatalogSearchLog<SearchCatalogEndpointBase>.Searched(_logger, text, kinds.Names.Count, total);
        return Result<CatalogSearchResponse>.Succeeded(new CatalogSearchResponse
        {
            Items = itemsValue!,
            Skip = skip,
            Take = take,
            Total = total,
            HasMore = total > skip + take,
            Kinds = kinds.Names.ToList(),
        });
    }

    // The searches of the stored kinds that were asked for. A kind with no search, or one that reads fewer matches than the page needs, is a
    // mistake of the host and fails the search rather than leaving the kind out.
    [ReturnsResultCodes(21643, 61642)]
    private Result<List<IRankedSearch>> Sources(CatalogKindSet kinds, int window)
    {
        var sources = new List<IRankedSearch>();
        foreach (var kind in RankedKinds.Where(kinds.Wants))
        {
            if (!_searches.TryGetValue(kind, out var source))
            {
                return Failure.From(CatalogSearchLog<SearchCatalogEndpointBase>.NoSourceForKind(_logger, kind));
            }

            if (window > source.MaxWindow)
            {
                return Failure.From(CatalogSearchLog<SearchCatalogEndpointBase>.WindowPastSource(_logger, kind, window, source.MaxWindow));
            }

            sources.Add(source);
        }

        return Result<List<IRankedSearch>>.Succeeded(sources);
    }

    // Names where the hits of a page sit, one question to each source for the hits it found, then makes the entries in the page's order.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<CatalogEntryDto>>> Place(List<CatalogCandidate> page, CancellationToken cancellationToken)
    {
        var placed = new Dictionary<SearchHit, SearchHit>(ReferenceEqualityComparer.Instance);
        foreach (var group in page.Where(candidate => candidate.Hit is not null).GroupBy(candidate => candidate.Source!))
        {
            var hits = group.Select(candidate => candidate.Hit!).ToList();
            var located = await group.Key.Place(hits, cancellationToken).ConfigureAwait(false);
            if (!located.HasSucceeded(out var locatedValue))
            {
                return located.PassUp<List<CatalogEntryDto>>();
            }

            // The answer keeps the order of the hits and leaves out the ones whose parents the caller cannot read.
            var next = 0;
            foreach (var hit in hits)
            {
                if (next < locatedValue!.Count && Same(hit, locatedValue[next]))
                {
                    placed[hit] = locatedValue[next++];
                }
            }
        }

        var entries = new List<CatalogEntryDto>();
        foreach (var candidate in page)
        {
            if (candidate.Entry is not null)
            {
                entries.Add(candidate.Entry);
            }
            else if (placed.TryGetValue(candidate.Hit!, out var hit))
            {
                entries.Add(ToEntry(candidate.Kind, hit));
            }
        }

        return Result<List<CatalogEntryDto>>.Succeeded(entries);
    }

    private static bool Same(SearchHit hit, SearchHit placed) =>
        hit.Key == placed.Key && hit.ParentKey == placed.ParentKey && string.Equals(hit.Name, placed.Name, StringComparison.Ordinal);

    // Why both: the parents are for a screen that opens the entity, the location is the same names as one line for a person to read.
    private static CatalogEntryDto ToEntry(string kind, SearchHit hit) => new()
    {
        EntityType = kind,
        Name = hit.Name,
        Description = hit.Description,
        Location = hit.Parents.Count == 0 ? null : string.Join(" / ", hit.Parents),
        Parents = hit.Parents.ToList(),
        Owner = hit.Owner,
    };

    // One read per provider, and only for a provider that serves a kind that was asked for.
    private IEnumerable<Func<CancellationToken, Task<Result<List<CatalogEntryDto>>>>> Reads(CatalogKindSet kinds)
    {
        if (kinds.Wants(CatalogKinds.DataSet))
            yield return ct => DataSetEntries.Read(_dataSets, ct);
        if (kinds.Wants(CatalogKinds.DataStore) || kinds.Wants(CatalogKinds.DataPath) || kinds.Wants(CatalogKinds.Container))
            yield return ct => DataStoreEntries.Read(_dataStores, kinds, ct);
        if (kinds.Wants(CatalogKinds.Calculation))
            yield return ct => CalculationEntries.Read(_calculations, ct);
        if (kinds.Wants(CatalogKinds.Transformation))
            yield return ct => TransformationEntries.Read(_transformations, ct);
        if (kinds.Wants(CatalogKinds.Pipeline))
            yield return ct => PipelineEntries.Read(_pipelines, ct);
    }
}
