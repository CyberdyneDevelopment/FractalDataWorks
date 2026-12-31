using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Reads the containers of all data stores one page at a time (FDW-2311). A page reads the rows of that page and the names above them, so its cost does
/// not grow with the number of containers. It also answers what the container lists ask of container descriptions (FDW-8144).
/// </summary>
/// <remarks>
/// A search looks for its text in a container's name and kind and, when the caller of this interface states that descriptions apply, in the container's
/// description and the descriptions of its fields and keys, as far as the <c>DescriptionSearchReach</c> setting says. Who may be shown a description is
/// for the caller of this interface to decide.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataStoreContainerPages
{
    /// <summary>Reads one page of containers in container-name order.</summary>
    /// <param name="condition">The condition on the container's own columns the page is narrowed by; none keeps every container.</param>
    /// <param name="search">The text the containers are searched for; none keeps every container the condition keeps.</param>
    /// <param name="descriptions">True to search the descriptions and give each container of the page its own; false to search names and kinds only and read no description.</param>
    /// <param name="skip">How many containers to pass.</param>
    /// <param name="take">How many containers the page holds, from 1 to <see cref="MaxTake"/>.</param>
    /// <param name="includeTotal">True to count the containers the condition and the search keep.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or the failure when a read failed, a description of a container of the page is broken, or the page is larger than a page may be.</returns>
    Task<Result<DataStoreContainerPage>> Page(
        IFilterNode? condition, DomainSearch? search, bool descriptions, int skip, int take, bool includeTotal, CancellationToken cancellationToken = default);

    /// <summary>Answers which of these containers a description says the searched text of: the container's own, or one of a field or key it holds.</summary>
    /// <param name="containerIds">The containers to look among, by logical id.</param>
    /// <param name="search">The text looked for and how it is compared.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The ids found, read in one query for each key chunk and without any description; none when the search reaches names only; or the failure of a read.
    /// </returns>
    Task<Result<IReadOnlyCollection<Guid>>> Described(
        IReadOnlyCollection<Guid> containerIds, DomainSearch search, CancellationToken cancellationToken = default);

    /// <summary>Reads the own descriptions of these containers, such as those a page shows.</summary>
    /// <param name="containerIds">The containers, by logical id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The description of each container that has one, by logical id; or the failure when one cannot be read or its parts are broken.</returns>
    Task<Result<IReadOnlyDictionary<Guid, string>>> Descriptions(
        IReadOnlyCollection<Guid> containerIds, CancellationToken cancellationToken = default);

    /// <summary>Gets the most containers one page may hold.</summary>
    int MaxTake { get; }
}
