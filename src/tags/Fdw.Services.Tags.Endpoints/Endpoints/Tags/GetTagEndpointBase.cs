using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Tags.Endpoints;

/// <summary>Reads one tag by name.</summary>
public abstract class GetTagEndpointBase : CrudGetEndpointBase<TagNameRequest, TagResponse>
{
    private readonly ITagConfigurationProvider _tags;

    /// <summary>Initializes a new instance of the <see cref="GetTagEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tags">Reads the tags.</param>
    protected GetTagEndpointBase(ILogger<GetTagEndpointBase> logger, ITagConfigurationProvider tags)
        : base(logger)
    {
        _tags = tags;
    }

    /// <inheritdoc />
    protected override string ResourceName => "tags";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(TagNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TagResponse?>> FindByIdentifier(TagNameRequest request, CancellationToken ct)
    {
        var tag = (await _tags.Get(request.Name, ct).ConfigureAwait(false)).NoValueWhenMissing();
        if (!tag.HasSucceeded(out var tagValue))
            return tag.PassUp<TagResponse?>();

        return tagValue is { } found
            ? Result<TagResponse?>.Succeeded(TagResponseMapper.From(found))
            : Result<TagResponse?>.NoValue();
    }
}
