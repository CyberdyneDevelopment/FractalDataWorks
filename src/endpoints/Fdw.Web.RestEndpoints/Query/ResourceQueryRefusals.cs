using Fdw.Results;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Query;

/// <summary>Refuses a query over a configuration resource, naming the resource.</summary>
internal sealed class ResourceQueryRefusals : IQueryRefusals
{
    private readonly string _resource;
    private readonly ILogger<ResourceQueryRefusals> _logger;

    /// <summary>Initializes a new instance of the <see cref="ResourceQueryRefusals"/> class.</summary>
    /// <param name="resource">The resource queried.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    public ResourceQueryRefusals(string resource, ILogger<ResourceQueryRefusals> logger)
    {
        _resource = resource;
        _logger = logger;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20001)]
    public Result<T> Invalid<T>(string reason)
        => Failure.From(EndpointLogger<ResourceQueryRefusals>.QueryRefused(_logger, _resource, reason));

    /// <inheritdoc/>
    [ReturnsResultCodes(20001)]
    [ReturnsCodesOfArgument(nameof(cause))]
    public Result<T> Invalid<T>(string reason, Result cause)
        => Failure.From([EndpointLogger<ResourceQueryRefusals>.QueryRefused(_logger, _resource, reason), .. cause.Messages]);
}
