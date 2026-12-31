namespace Fdw.WebMcp.Mcp;

/// <summary>
/// Whether this host serves the MCP endpoint: set by <see cref="WebMcpMcpHosting"/>'s Initialize and read by <see cref="WebMcpMcpStart"/> when the host starts.
/// </summary>
internal sealed class WebMcpMcpRoute
{
    /// <summary>Gets or sets a value indicating whether Initialize mapped the endpoint; a host whose Initialize has not run serves no MCP, and nothing is asked of its row.</summary>
    public bool IsMapped { get; set; }
}
