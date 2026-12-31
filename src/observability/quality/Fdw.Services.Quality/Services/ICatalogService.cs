using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Quality.Configuration;

namespace Fdw.Services.Quality.Services;

/// <summary>
/// Service interface for data catalog and business glossary operations.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ICatalogService
{
    /// <summary>
    /// Searches glossary terms.
    /// </summary>
    /// <param name="query">Optional search query.</param>
    /// <param name="categoryId">Optional category filter: the identity of the Glossary category the terms sit under.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing matching glossary terms.</returns>
    Task<Result<IReadOnlyList<GlossaryTermImplementationConfiguration>>> SearchTerms(string? query, Guid? categoryId, CancellationToken ct = default);

    /// <summary>
    /// Creates a new glossary term.
    /// </summary>
    /// <param name="term">The term configuration to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing the created term configuration.</returns>
    Task<Result<GlossaryTermImplementationConfiguration>> CreateTerm(GlossaryTermImplementationConfiguration term, CancellationToken ct = default);

    /// <summary>
    /// Updates an existing glossary term.
    /// </summary>
    /// <param name="id">The term identifier.</param>
    /// <param name="term">The updated term configuration.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing the updated term configuration.</returns>
    Task<Result<GlossaryTermImplementationConfiguration>> UpdateTerm(Guid id, GlossaryTermImplementationConfiguration term, CancellationToken ct = default);

    /// <summary>
    /// Deletes a glossary term.
    /// </summary>
    /// <param name="id">The term identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result indicating success or failure.</returns>
    Task<Result> DeleteTerm(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Gets a glossary term by identifier.
    /// </summary>
    /// <param name="id">The term identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing the term configuration.</returns>
    Task<Result<GlossaryTermImplementationConfiguration>> GetTerm(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Gets the annotation for a DataSet.
    /// </summary>
    /// <param name="dataSetName">The DataSet name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing the annotation configuration.</returns>
    Task<Result<DataSetAnnotationImplementationConfiguration>> GetAnnotation(string dataSetName, CancellationToken ct = default);

    /// <summary>
    /// Updates the annotation for a DataSet.
    /// </summary>
    /// <param name="dataSetName">The DataSet name.</param>
    /// <param name="annotation">The updated annotation configuration.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing the updated annotation configuration.</returns>
    Task<Result<DataSetAnnotationImplementationConfiguration>> UpdateAnnotation(string dataSetName, DataSetAnnotationImplementationConfiguration annotation, CancellationToken ct = default);

    /// <summary>
    /// Searches the catalog for items matching a query.
    /// </summary>
    /// <param name="query">The search query.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result containing matching catalog items.</returns>
    Task<Result<IReadOnlyList<CatalogSearchResult>>> Search(string query, CancellationToken ct = default);
}