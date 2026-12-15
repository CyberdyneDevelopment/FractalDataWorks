using Fdw.Data;

namespace Fdw.Services.Data.Abstractions;

/// <summary>A text a domain list is searched for, and how a value is compared with it (FDW-8143).</summary>
/// <remarks>
/// The provider answering the list states which of its record's fields the text is looked for in, and which descriptions belong to its things; how far the
/// search reaches into those descriptions is the <c>DescriptionSearchReach</c> setting. Descriptions are stored in parts: a text is found inside any one part
/// and not across the boundary between two.
/// </remarks>
public sealed class DomainSearch
{
    /// <summary>Initializes a new instance of the <see cref="DomainSearch"/> class.</summary>
    /// <param name="text">The text looked for.</param>
    /// <param name="match">The operator a value is compared with the text by: contains, starts with or equal for a description.</param>
    public DomainSearch(string text, IFilterOperator match)
    {
        Text = text;
        Match = match;
    }

    /// <summary>Gets the text looked for.</summary>
    public string Text { get; }

    /// <summary>Gets the operator a value is compared with the text by.</summary>
    public IFilterOperator Match { get; }
}
