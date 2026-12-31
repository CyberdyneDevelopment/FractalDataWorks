using System;
using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Mcp.Hosting;

/// <summary>
/// Composes an MCP server from the tool packages the application references.
/// </summary>
/// <remarks>
/// <para>
/// This is the MCP counterpart to how an FDW API server is composed. An API server references
/// endpoint packages and FastEndpoints discovers their endpoints; an MCP server references tool
/// packages and this method discovers their tool classes through <see cref="McpToolTypes"/>,
/// which each package's module initializer populates at assembly load.
/// </para>
/// <para>
/// The entry-point application must reference <c>Fdw.Registration.SourceGenerators</c> for those
/// module initializers to be emitted; without it the collection is empty at runtime.
/// </para>
/// </remarks>
public static class McpServerHostExtensions
{
    /// <summary>
    /// Registers the MCP server and composes every tool class declared by the referenced tool
    /// packages onto it.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="logger">Optional logger; falls back to <see cref="NullLogger.Instance"/>.</param>
    /// <returns>
    /// The configured builder on success, so the caller can chain a transport. A failure when no
    /// tool package is referenced — a server with no tools is a composition mistake, not a
    /// degraded-but-serviceable state, so it is reported rather than started empty.
    /// </returns>
    [ReturnsResultCodes(61200)]
    public static Result<IMcpServerBuilder> AddFdwMcpServer<TOwner>(
        this IServiceCollection services,
        ILogger<TOwner>? logger = null)
    {
        var resolvedLogger = logger ?? NullLogger<TOwner>.Instance;

        var toolClasses = new List<Type>();

        foreach (var toolType in McpToolTypes.All())
        {
            toolClasses.Add(toolType.ToolClass);
            McpHostingLog<TOwner>.ToolTypeRegistered(resolvedLogger, toolType.Name, toolType.ToolClass.ToString());
        }

        if (toolClasses.Count == 0)
        {
            return Failure.From(McpHostingLog<TOwner>.NoToolTypesRegistered(resolvedLogger));
        }

        var builder = services.AddMcpServer();
        // Why the cast: a List<Type> binds to WithTools<TToolType>(TToolType target), which searches List<Type> and registers nothing.
        builder.WithTools((IEnumerable<Type>)toolClasses, serializerOptions: null);

        McpHostingLog<TOwner>.CompositionComplete(resolvedLogger, toolClasses.Count);

        return Result<IMcpServerBuilder>.Succeeded(builder);
    }
}
