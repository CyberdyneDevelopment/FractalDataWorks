using Microsoft.AspNetCore.Routing;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// The route table of the host that serves WebMCP: set by <see cref="WebMcpHosting"/>'s Initialize and read by <see cref="WebMcpHostStart"/> when the host starts.
/// </summary>
/// <remarks>
/// Why the app's own route builder and not a resolved <c>EndpointDataSource</c>: the composite is not reliably resolvable from the container, and a tool
/// resolved against any other table than this application's is a route that will not match.
/// </remarks>
internal sealed class WebMcpRouteTable
{
    /// <summary>Gets or sets the table; <see langword="null"/> in a host whose Initialize has not run, which serves no WebMCP.</summary>
    public IEndpointRouteBuilder? Endpoints { get; set; }
}
