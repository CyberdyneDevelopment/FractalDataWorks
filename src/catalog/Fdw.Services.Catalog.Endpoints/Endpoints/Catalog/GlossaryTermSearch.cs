using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// Finds the glossary terms closest to a text, asking the term provider for ordered windows and for a count, so the whole glossary is never
/// read to rank it (FDW-2312).
/// </summary>
/// <remarks>
/// <para>
/// The windows are those of <c>RankedRowSearch</c>: the names that start with the text, then (only when that window is short) the names that
/// contain it and the definitions or acronym expansions that contain it, twice the window each. Each term is ranked again here by
/// <see cref="SearchRank"/> over its name and its description (what an acronym stands for, then the definition), so a term ranks the same
/// as every other kind.
/// </para>
/// <para>
/// A term is a domain row, read as the caller by the provider, so a term the caller may not see is not found and not counted. Terms with
/// the same name come in the order the provider gives them.
/// </para>
/// </remarks>
internal sealed class GlossaryTermSearch : IRankedSearch
{
    private readonly IGlossaryTermConfigurationProvider _terms;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly ILogger<SearchCatalogEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GlossaryTermSearch"/> class.</summary>
    /// <param name="terms">Supplies the glossary terms.</param>
    /// <param name="gateways">The configuration gateways, whose most keys in one statement is the most matches this search reads (FDW-7106).</param>
    /// <param name="logger">The logger.</param>
    internal GlossaryTermSearch(IGlossaryTermConfigurationProvider terms, IConfigurationGatewayProvider gateways, ILogger<SearchCatalogEndpointBase>? logger)
    {
        _terms = terms;
        _gateways = gateways;
        _logger = logger ?? NullLogger<SearchCatalogEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public string Kind => CatalogKinds.GlossaryTerm;

    /// <inheritdoc />
    public int MaxWindow => _gateways.KeyChunkSize;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<SearchPage>> Search(string text, int window, CancellationToken cancellationToken = default)
    {
        if (window < 1 || window > MaxWindow)
        {
            return Failure.From(ConfigurationRowReaderLog<SearchCatalogEndpointBase>.WindowRefused(_logger, nameof(GlossaryTermDomainConfiguration), window, MaxWindow));
        }

        var found = new Dictionary<Guid, Found>();
        var matches = text.Length == 0
            ? await Browse(window, found, cancellationToken).ConfigureAwait(false)
            : await Find(text, window, found, cancellationToken).ConfigureAwait(false);
        if (!matches.HasSucceeded(out var matchesValue))
        {
            return matches.PassUp<SearchPage>();
        }

        var closest = found.Values
            .OrderBy(candidate => candidate.Hit.Rank)
            .ThenBy(candidate => candidate.Hit.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Term.Id)
            .Take(window)
            .Select(candidate => candidate.Hit)
            .ToList();
        return Result<SearchPage>.Succeeded(new SearchPage(closest, matchesValue));
    }

    /// <inheritdoc />
    /// <remarks>A term sits under nothing, so it is placed as it is.</remarks>
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<SearchHit>>> Place(IReadOnlyList<SearchHit> hits, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<IReadOnlyList<SearchHit>>>(Result<IReadOnlyList<SearchHit>>.Succeeded(hits));

    // No text: every term matches equally, so the first terms by name are the answer.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> Browse(
        int window, Dictionary<Guid, Found> found, CancellationToken cancellationToken)
    {
        var read = await Read(null, window, true, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<int>();
        }

        Add(found, readValue!.Terms, string.Empty);
        return Counted(readValue.Total);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> Find(
        string text, int window, Dictionary<Guid, Found> found, CancellationToken cancellationToken)
    {
        var starting = await Read(Condition(nameof(GlossaryTermDomainConfiguration.Name), "StartsWith", text), window, false, cancellationToken).ConfigureAwait(false);
        if (!starting.HasSucceeded(out var startingValue))
        {
            return starting.PassUp<int>();
        }

        Add(found, startingValue!.Terms, text);

        // A full window of names that start with the text holds the closest terms; only a short one leaves room for the wider classes.
        if (startingValue!.Terms.Count < window)
        {
            var inName = await Read(Condition(nameof(GlossaryTermDomainConfiguration.Name), "Contains", text), 2 * window, false, cancellationToken).ConfigureAwait(false);
            if (!inName.HasSucceeded(out var inNameValue))
            {
                return inName.PassUp<int>();
            }

            Add(found, inNameValue!.Terms, text);

            var inDescription = await Read(InDescription(text), 2 * window, false, cancellationToken).ConfigureAwait(false);
            if (!inDescription.HasSucceeded(out var inDescriptionValue))
            {
                return inDescription.PassUp<int>();
            }

            Add(found, inDescriptionValue!.Terms, text);
        }

        var counted = await Read(Either(text), 1, true, cancellationToken).ConfigureAwait(false);
        return !counted.HasSucceeded(out var countedValue) ? counted.PassUp<int>() : Counted(countedValue!.Total);
    }

    [ReturnsResultCodes(91644)]
    private Result<int> Counted(int? total) =>
        total is { } counted
            ? Result<int>.Succeeded(counted)
            : Failure.From(CatalogSearchLog<SearchCatalogEndpointBase>.TermsNotCounted(_logger));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TermsRead>> Read(
        IFilterNode? condition, int take, bool includeTotal, CancellationToken cancellationToken)
    {
        var filter = condition is null ? null : new FilterExpression { Root = condition };
        var page = await _terms.Get(new DomainQuery(filter, ByName(), 0, take, includeTotal, null), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue))
        {
            return page.PassUp<TermsRead>();
        }

        var terms = new List<GlossaryTermDomainConfiguration>();
        await foreach (var term in pageValue!.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            terms.Add(term);
        }

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<TermsRead>()
            : Result<TermsRead>.Succeeded(new TermsRead(terms, pageValue.Total));
    }

    // Ranks each term here, by the rule every source shares, and keeps one of a term that more than one window read. A term the store
    // finds that the rule does not (the store compares accents or width differently) ranks 3: it matched, and nothing about it is closer.
    private static void Add(Dictionary<Guid, Found> found, List<GlossaryTermDomainConfiguration> terms, string text)
    {
        foreach (var term in terms)
        {
            var description = term.StandsFor is { Length: > 0 } standsFor ? string.Concat(standsFor, ". ", term.Definition) : term.Definition;
            var rank = SearchRank.Of(term.Name, description, text);
            found[term.Id] = new Found(term, new SearchHit(
                term.Name, description, 0, rank == SearchRank.NoMatch ? 3 : rank, string.Empty, 0, string.IsNullOrWhiteSpace(term.Owner) ? null : term.Owner));
        }
    }

    // The terms one read returned, and the number the store counted when it was asked to.
    private sealed record TermsRead(List<GlossaryTermDomainConfiguration> Terms, int? Total);

    // A term and the hit it makes, kept together so the hits can be ordered by the term's key.
    private sealed record Found(GlossaryTermDomainConfiguration Term, SearchHit Hit);

    private static FilterCondition Condition(string property, string operatorName, string text) =>
        new() { PropertyName = property, Operator = FilterOperators.ByName(operatorName), Value = text };

    // The definition contains the text, or what an acronym stands for does.
    private static FilterGroup InDescription(string text) => new()
    {
        Operator = LogicalOperator.Or,
        Nodes =
        [
            Condition(nameof(GlossaryTermDomainConfiguration.Definition), "Contains", text),
            Condition(nameof(GlossaryTermDomainConfiguration.StandsFor), "Contains", text),
        ],
    };

    // The name, definition or acronym expansion contains the text: the terms the text finds, whatever their rank.
    private static FilterGroup Either(string text) => new()
    {
        Operator = LogicalOperator.Or,
        Nodes =
        [
            Condition(nameof(GlossaryTermDomainConfiguration.Name), "Contains", text),
            Condition(nameof(GlossaryTermDomainConfiguration.Definition), "Contains", text),
            Condition(nameof(GlossaryTermDomainConfiguration.StandsFor), "Contains", text),
        ],
    };

    private static OrderingExpression ByName() => new()
    {
        OrderedFields = [new OrderedField { PropertyName = nameof(GlossaryTermDomainConfiguration.Name), Direction = SortDirections.ByName("Ascending") }],
    };
}
