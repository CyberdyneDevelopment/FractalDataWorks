using Fdw.Data.Abstractions;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// A filter node that holds for a domain record when its own description says a text (FDW-8148): what a domain query asks by filtering on a field the route
/// declares as the description.
/// </summary>
/// <remarks>
/// No connection ever receives it. The domain provider answering the query replaces it with the condition the descriptions service writes over the description
/// table, in the caller's language and by the part rules (contains any part, starts with part 1, equal part 1 with no part 2), so the page, its order and its
/// total come from the one query. A provider that declares no description refuses a query that holds it.
/// </remarks>
public sealed class OwnDescriptionFilter : IFilterNode
{
    /// <summary>Initializes a new instance of the <see cref="OwnDescriptionFilter"/> class.</summary>
    /// <param name="search">The text the description is compared with, and how.</param>
    public OwnDescriptionFilter(DomainSearch search)
    {
        Search = search;
    }

    /// <summary>Gets the text the description is compared with, and how.</summary>
    public DomainSearch Search { get; }
}
