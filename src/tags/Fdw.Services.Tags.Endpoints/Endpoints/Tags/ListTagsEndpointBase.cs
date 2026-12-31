using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tags.Endpoints;

/// <summary>Lists the tags the caller can see.</summary>
public abstract class ListTagsEndpointBase : CrudListEndpointBase<TagResponse>
{
    private readonly ITagConfigurationProvider _tags;

    /// <summary>Initializes a new instance of the <see cref="ListTagsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tags">Reads the tags.</param>
    protected ListTagsEndpointBase(ILogger<ListTagsEndpointBase> logger, ITagConfigurationProvider tags)
        : base(logger)
    {
        _tags = tags;
    }

    /// <inheritdoc />
    protected override string ResourceName => "tags";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the tags in name order, paged. ?q= finds text in the name and the description, as far as the DescriptionSearchReach setting reaches, in the one " +
        "query that reads the tags and their descriptions; ?match= says how the text is compared; ?id= keeps those ids.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<TagResponse>>> LoadItems(CancellationToken ct)
    {
        var tags = await _tags.ReadEvery(Search.Ids, Search.Search, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
        return tags.HasSucceeded(out var tagsValue) && tagsValue is { } all
            ? Result<List<TagResponse>>.Succeeded([.. all.Select(TagResponseMapper.From).OrderBy(tag => tag.Name, System.StringComparer.OrdinalIgnoreCase)])
            : tags.PassUp<List<TagResponse>>();
    }
}
