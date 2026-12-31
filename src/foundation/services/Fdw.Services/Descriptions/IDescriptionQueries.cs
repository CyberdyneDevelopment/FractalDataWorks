using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Descriptions;

/// <summary>
/// Supplies the parts of a query that let a domain read and search its descriptions with its own rows (FDW-8143). The descriptions service implements it: it
/// alone states the table the descriptions are in, its columns, the language of today and which rows are current.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDescriptionQueries
{
    /// <summary>
    /// Answers the filter nodes that each hold for a record when a description of it says the searched text, as far as the search reaches
    /// (<c>DescriptionSearchReach</c>): its own description, and the descriptions of what it contains.
    /// </summary>
    /// <param name="keyField">The record's field that a description states it as its thing, or as its thing's owner.</param>
    /// <param name="descriptionType">The description type of the record itself.</param>
    /// <param name="containedTypes">The description types of the things the record owns.</param>
    /// <param name="search">The text looked for and how it is compared.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The nodes, any of which holding selects the record; none when the search reaches names only; or a failure when the reach or the language cannot be
    /// read, or a description cannot be compared that way.
    /// </returns>
    Task<Result<IReadOnlyList<IFilterNode>>> Matching(
        string keyField, string descriptionType, IReadOnlyList<string> containedTypes, DomainSearch search, CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers what <see cref="Matching"/> answers for a record whose contained things are reached through rows of other containers (FDW-8144): its own
    /// description, and the description of any current row it contains, as far as the search reaches.
    /// </summary>
    /// <param name="keyField">The record's field that its own description states as its thing.</param>
    /// <param name="descriptionType">The description type of the record itself.</param>
    /// <param name="contained">The rows the record contains whose descriptions are searched.</param>
    /// <param name="search">The text looked for and how it is compared.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The nodes, any of which holding selects the record; none when the search reaches names only; or a failure when the reach or the language cannot be
    /// read, or a description cannot be compared that way.
    /// </returns>
    Task<Result<IReadOnlyList<IFilterNode>>> MatchingWithRows(
        string keyField, string descriptionType, IReadOnlyList<DescribedRows> contained, DomainSearch search, CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers the filter node that holds for a record when its own description of one type says the text (FDW-8148, FDW-8149): what a filter on a declared
    /// description or a ranked search over described rows asks. The <c>DescriptionSearchReach</c> setting is not read: the caller names the description itself.
    /// </summary>
    /// <param name="keyField">The record's field that its own description states as its thing.</param>
    /// <param name="descriptionType">The description type of the record.</param>
    /// <param name="search">The text looked for and how it is compared: a part holds it (contains), part 1 starts with it, or part 1 is it and no part follows (equal).</param>
    /// <param name="cancellationToken">Cancels the read of the language setting.</param>
    /// <returns>The node; or a failure when the language of today is not stated, or a description cannot be compared that way.</returns>
    Task<Result<IFilterNode>> Describing(string keyField, string descriptionType, DomainSearch search, CancellationToken cancellationToken = default);

    /// <summary>Answers the join that reads a record's own description with its row, its parts put together.</summary>
    /// <param name="descriptionType">The description type of the record.</param>
    /// <param name="keyField">The record's field that its description states as its thing.</param>
    /// <param name="cancellationToken">Cancels the read of the language setting.</param>
    /// <returns>The join, or a failure when the language of today is not stated.</returns>
    Task<Result<IJoinExpression>> OwnText(string descriptionType, string keyField, CancellationToken cancellationToken = default);

    /// <summary>Reads the own descriptions of things whose rows were read without them, such as one record read by name.</summary>
    /// <param name="descriptionType">The description type of the things.</param>
    /// <param name="thingIds">The things.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The text of each thing that has one, by identity; or a failure when they cannot be read or their parts are broken.</returns>
    Task<Result<IReadOnlyDictionary<Guid, string>>> OwnTexts(
        string descriptionType, IReadOnlyCollection<Guid> thingIds, CancellationToken cancellationToken = default);

    /// <summary>Takes a record's own description from a row read with <see cref="OwnText"/>'s join.</summary>
    /// <param name="row">The row, by column name.</param>
    /// <param name="join">The join the row was read with.</param>
    /// <param name="descriptionType">The description type of the record.</param>
    /// <param name="thingId">The record's identity.</param>
    /// <param name="take">Receives the text; not called when the record has no description.</param>
    /// <param name="cancellationToken">Cancels the read of the language setting a broken-parts failure names.</param>
    /// <returns>Success, or a failure when the row holds no gathered columns or the parts are not 1 to n without a gap or a repeat.</returns>
    Task<Result> Take(
        IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks, as a host starts, that a data store which holds a searched domain's table declares the descriptions container exactly once: the one query that searches
    /// the domain's list and reads its descriptions reads both (FDW-8143).
    /// </summary>
    /// <param name="dataStoreName">The data store the domain's table is read from.</param>
    /// <param name="containerName">The domain's table container.</param>
    /// <returns>Success, also for a store that does not hold the domain's table; a coded failure when it holds the table and declares the descriptions container other than once.</returns>
    Result DeclaredBeside(string dataStoreName, string containerName);
}
