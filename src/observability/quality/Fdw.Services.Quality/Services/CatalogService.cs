using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Quality.Configuration;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Quality.Services;

/// <summary>
/// Implementation of data catalog and business glossary operations.
/// </summary>
public sealed class CatalogService : ICatalogService
{
    private readonly ILogger<CatalogService> _logger;
    private readonly IOptionsMonitor<List<GlossaryTermImplementationConfiguration>> _termsMonitor;
    private readonly IOptionsMonitor<List<DataSetAnnotationImplementationConfiguration>> _annotationsMonitor;
    private readonly List<GlossaryTermImplementationConfiguration> _inMemoryTerms = new();
    private readonly Dictionary<string, DataSetAnnotationImplementationConfiguration> _inMemoryAnnotations = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogService"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="termsMonitor">The glossary terms configuration monitor.</param>
    /// <param name="annotationsMonitor">The annotations configuration monitor.</param>
    public CatalogService(
        ILoggerFactory loggerFactory,
        IOptionsMonitor<List<GlossaryTermImplementationConfiguration>> termsMonitor,
        IOptionsMonitor<List<DataSetAnnotationImplementationConfiguration>> annotationsMonitor)
    {
        _logger = loggerFactory.CreateLogger<CatalogService>();
        _termsMonitor = termsMonitor;
        _annotationsMonitor = annotationsMonitor;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<GlossaryTermImplementationConfiguration>>> SearchTerms(string? query, Guid? categoryId, CancellationToken ct = default)
    {
        CatalogLog<CatalogService>.SearchingTerms(_logger, query ?? string.Empty, categoryId);

        var results = _inMemoryTerms.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            results = results.Where(t =>
                t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.Definition.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        if (categoryId is { } category)
        {
            results = results.Where(t => t.CategoryId == category);
        }

        var list = results.ToList();
        return Task.FromResult(Result<IReadOnlyList<GlossaryTermImplementationConfiguration>>.Succeeded(list));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(41000, 91000)]
    public Task<Result<GlossaryTermImplementationConfiguration>> CreateTerm(GlossaryTermImplementationConfiguration term, CancellationToken ct = default)
    {
        try
        {
            if (_inMemoryTerms.Any(t => t.Name.Equals(term.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult<Result<GlossaryTermImplementationConfiguration>>(Failure.From(CatalogLog<CatalogService>.DuplicateTermName(_logger, term.Name)));
            }

            term.Id = term.Id == Guid.Empty ? Guid.NewGuid() : term.Id;
            _inMemoryTerms.Add(term);

            CatalogLog<CatalogService>.TermCreated(_logger, term.Name, term.CategoryId);
            return Task.FromResult(Result<GlossaryTermImplementationConfiguration>.Succeeded(term));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<GlossaryTermImplementationConfiguration>>(Failure.From(CatalogLog<CatalogService>.OperationFailed(_logger, ex, "CreateTerm")));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31000)]
    public Task<Result<GlossaryTermImplementationConfiguration>> UpdateTerm(Guid id, GlossaryTermImplementationConfiguration term, CancellationToken ct = default)
    {
        var existing = _inMemoryTerms.FirstOrDefault(t => t.Id == id);
        if (existing == null)
        {
            return Task.FromResult<Result<GlossaryTermImplementationConfiguration>>(Failure.From(CatalogLog<CatalogService>.TermNotFound(_logger, id)));
        }

        _inMemoryTerms.Remove(existing);
        term.Id = id;
        _inMemoryTerms.Add(term);

        CatalogLog<CatalogService>.TermUpdated(_logger, term.Name);
        return Task.FromResult(Result<GlossaryTermImplementationConfiguration>.Succeeded(term));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31000)]
    public Task<Result> DeleteTerm(Guid id, CancellationToken ct = default)
    {
        var existing = _inMemoryTerms.FirstOrDefault(t => t.Id == id);
        if (existing == null)
        {
            return Task.FromResult<Result>(Failure.From(CatalogLog<CatalogService>.TermNotFound(_logger, id)));
        }

        _inMemoryTerms.Remove(existing);
        CatalogLog<CatalogService>.TermDeleted(_logger, existing.Name);
        return Task.FromResult(Result.Succeeded());
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31000)]
    public Task<Result<GlossaryTermImplementationConfiguration>> GetTerm(Guid id, CancellationToken ct = default)
    {
        var term = _inMemoryTerms.FirstOrDefault(t => t.Id == id);
        if (term == null)
        {
            return Task.FromResult<Result<GlossaryTermImplementationConfiguration>>(Failure.From(CatalogLog<CatalogService>.TermNotFound(_logger, id)));
        }

        return Task.FromResult(Result<GlossaryTermImplementationConfiguration>.Succeeded(term));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31001)]
    public Task<Result<DataSetAnnotationImplementationConfiguration>> GetAnnotation(string dataSetName, CancellationToken ct = default)
    {
        CatalogLog<CatalogService>.LoadingAnnotation(_logger, dataSetName);

        if (!_inMemoryAnnotations.TryGetValue(dataSetName, out var annotation))
        {
            return Task.FromResult<Result<DataSetAnnotationImplementationConfiguration>>(Failure.From(CatalogLog<CatalogService>.AnnotationNotFound(_logger, dataSetName)));
        }

        return Task.FromResult(Result<DataSetAnnotationImplementationConfiguration>.Succeeded(annotation));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<DataSetAnnotationImplementationConfiguration>> UpdateAnnotation(string dataSetName, DataSetAnnotationImplementationConfiguration annotation, CancellationToken ct = default)
    {
        annotation.DataSetName = dataSetName;
        _inMemoryAnnotations[dataSetName] = annotation;

        CatalogLog<CatalogService>.AnnotationUpdated(_logger, dataSetName);
        return Task.FromResult(Result<DataSetAnnotationImplementationConfiguration>.Succeeded(annotation));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Task<Result<IReadOnlyList<CatalogSearchResult>>> Search(string query, CancellationToken ct = default)
    {
        var results = new List<CatalogSearchResult>();

        // Search glossary terms
        var matchingTerms = _inMemoryTerms.Where(t =>
            t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Definition.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var term in matchingTerms)
        {
            var relevance = CalculateRelevance(query, term.Name, term.Definition);
            results.Add(new CatalogSearchResult("GlossaryTerm", term.Name, term.Definition, relevance));
        }

        // Search annotations
        var matchingAnnotations = _inMemoryAnnotations.Values.Where(a =>
            a.DataSetName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            (a.Description != null && a.Description.Contains(query, StringComparison.OrdinalIgnoreCase)));

        foreach (var annotation in matchingAnnotations)
        {
            var relevance = CalculateRelevance(query, annotation.DataSetName, annotation.Description);
            results.Add(new CatalogSearchResult("DataSet", annotation.DataSetName, annotation.Description, relevance));
        }

        var sortedResults = results.OrderByDescending(r => r.Relevance).ToList();
        CatalogLog<CatalogService>.SearchCompleted(_logger, query, sortedResults.Count);

        return Task.FromResult(Result<IReadOnlyList<CatalogSearchResult>>.Succeeded(sortedResults));
    }

    private static double CalculateRelevance(string query, string name, string? description)
    {
        double score = 0.0;

        if (name.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            score += 1.0;
        }
        else if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            score += 0.7;
        }

        if (description != null && description.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            score += 0.3;
        }

        return score;
    }
}
