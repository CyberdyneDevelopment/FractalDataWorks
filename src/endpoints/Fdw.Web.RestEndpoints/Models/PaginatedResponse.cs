using System.Collections.Generic;
using System.Text.Json.Serialization;
using Fdw.Services.Abstractions;

namespace Fdw.Web.RestEndpoints.Models;

/// <summary>
/// Response wrapper for paginated list endpoints.
/// Contains the items for the current page and pagination metadata.
/// </summary>
/// <typeparam name="T">The type of items in the response.</typeparam>
public sealed class PaginatedResponse<T>
{
    /// <summary>
    /// Gets the items for this page.
    /// </summary>
    public required IReadOnlyList<T> Items { get; init; }

    /// <summary>
    /// Gets the number of items skipped.
    /// </summary>
    public required int Skip { get; init; }

    /// <summary>
    /// Gets the maximum number of items requested.
    /// </summary>
    public required int Take { get; init; }

    /// <summary>
    /// Gets the total number of items available across all pages.
    /// </summary>
    public required int TotalCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether there are more items beyond this page.
    /// </summary>
    public bool HasMore => Skip + Items.Count < TotalCount;

    /// <summary>
    /// Gets the members the list answered without (FDW-8360): one for each member the read selected and could not compose, whatever page is asked, with its code.
    /// Empty when every member was composed.
    /// </summary>
    /// <remarks>
    /// Why on every page and whatever the filters: a member that could not be composed has none of the fields a filter or the page order reads, so the answer states
    /// it rather than leaving it out without a word. They are not counted in <see cref="TotalCount"/>.
    /// </remarks>
    public IReadOnlyList<LeftOutListMember> LeftOut { get; init; } = [];

    /// <summary>
    /// Gets a notice about the whole page, or null (FDW-10803): something true of this answer that is not a failure, which the endpoint sets and the client reads. Null, and
    /// left out of the JSON, unless a route sets one, so a list that sets none reads as before. The server settings list sets it when a description could not be read and there
    /// is no search; the search over descriptions, which cannot be done without the language, still fails.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notice { get; init; }

    /// <summary>
    /// Creates a new <see cref="PaginatedResponse{T}"/> from the provided data.
    /// </summary>
    /// <param name="items">The items for the current page.</param>
    /// <param name="skip">The number of items skipped.</param>
    /// <param name="take">The maximum number of items requested.</param>
    /// <param name="totalCount">The total number of items available.</param>
    /// <returns>A new paginated response instance.</returns>
    public static PaginatedResponse<T> Create(
        IReadOnlyList<T> items,
        int skip,
        int take,
        int totalCount)
    {
        return new PaginatedResponse<T>
        {
            Items = items,
            Skip = skip,
            Take = take,
            TotalCount = totalCount
        };
    }
}
