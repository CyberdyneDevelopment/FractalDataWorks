using System.Diagnostics.CodeAnalysis;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// MessageLogging for WebMCP tool discovery and serving operations.
/// EventIds are categorized numbers (<c>Category = Id / 10000</c>). Failures take the catalogue's
/// canonical numbers, so the number carries the meaning: 40000 InvalidState, 60000
/// ConfigurationMissing, 60001 NotConfigured, 60002 NotRegistered, 60004 ConfigurationInvalid.
/// Operational traces take this package's open band: 11018-11037 informational/operational, 51002
/// auth, 61004-61017 configuration (61008-61014: where the host's own address comes from, FDW-5721;
/// 61015-61017: how a tool's request is described, FDW-6143). 20002 ValidationFailed is the canonical number for a call whose
/// arguments do not match the tool's description.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[ExcludeFromCodeCoverage(Justification = "MessageLogging partial class - implementation is source-generated")]
[MessageLoggingTypeCode("HOSTING")]
internal static partial class WebMcpLog<T>
{
    [MessageLogging(EventId = 11018, Level = LogLevel.Debug, Message = "Resolving declared WebMCP tool '{typeName}' against the route table")]
    public static partial IGenericMessage DiscoveringTool(ILogger<T> logger, string typeName);

    [MessageLogging(EventId = 11019, Level = LogLevel.Debug, Message = "WebMCP tool registered: '{name}' → {method} {route}")]
    public static partial IGenericMessage ToolDiscovered(ILogger<T> logger, string name, string route, string method);

    [MessageLogging(EventId = 61004, Level = LogLevel.Warning, Message = "WebMCP tool skipped (no route resolved): '{typeName}'")]
    public static partial IGenericMessage ToolSkipped(ILogger<T> logger, string typeName);

    [MessageLogging(EventId = 61006, Level = LogLevel.Warning, Message = "WebMCP tool skipped (ambiguous route): '{typeName}' maps {candidateCount} route/verb pair(s); set WebMcpTool.HttpMethod to choose one")]
    public static partial IGenericMessage ToolRouteAmbiguous(ILogger<T> logger, string typeName, int candidateCount);

    [MessageLogging(EventId = 11020, Level = LogLevel.Information, Message = "WebMCP registration complete: {count} tool(s) registered")]
    public static partial IGenericMessage ToolsRegistered(ILogger<T> logger, int count);

    [MessageLogging(EventId = 11021, Level = LogLevel.Trace, Message = "Serving /.well-known/webmcp.js ({toolCount} tools)")]
    public static partial IGenericMessage ServingWebMcpJs(ILogger<T> logger, int toolCount);

    [MessageLogging(EventId = 51002, Level = LogLevel.Warning, Message = "WebMCP agent key rejected for route '{route}'")]
    public static partial IGenericMessage AgentKeyRejected(ILogger<T> logger, string route);

    [MessageLogging(EventId = 11022, Level = LogLevel.Information, Message = "WebMCP agent key accepted: '{label}' acting as user '{userId}'")]
    public static partial IGenericMessage AgentKeyAccepted(ILogger<T> logger, string label, string userId);

    [MessageLogging(EventId = 11023, Level = LogLevel.Debug, Message = "WebMCP agent request authenticated: '{label}' (userId={userId}) → {route}")]
    public static partial IGenericMessage AgentRequestAuthenticated(ILogger<T> logger, string label, string userId, string route);

    [MessageLogging(EventId = 11025, Level = LogLevel.Trace, Message = "WebMCP route resolved for '{typeName}': '{route}' (via {strategy})")]
    public static partial IGenericMessage RouteResolved(ILogger<T> logger, string typeName, string route, string strategy);

    [MessageLogging(EventId = 11026, Level = LogLevel.Trace, Message = "WebMCP HTTP method resolved for '{typeName}': {httpMethod} (via {strategy})")]
    public static partial IGenericMessage HttpMethodResolved(ILogger<T> logger, string typeName, string httpMethod, string strategy);

    [MessageLogging(EventId = 11027, Level = LogLevel.Trace, Message = "WebMCP endpoint types resolved for '{typeName}': request={requestType}, response={responseType}")]
    public static partial IGenericMessage EndpointTypesResolved(ILogger<T> logger, string typeName, string requestType, string responseType);

    [MessageLogging(EventId = 11028, Level = LogLevel.Trace, Message = "WebMCP generating script for {toolCount} tool(s)")]
    public static partial IGenericMessage GeneratingScript(ILogger<T> logger, int toolCount);

    [MessageLogging(EventId = 11029, Level = LogLevel.Trace, Message = "WebMCP emitted tool '{name}': {httpMethod} {route} ({propertyCount} schema property/properties)")]
    public static partial IGenericMessage ToolScriptEmitted(ILogger<T> logger, string name, string httpMethod, string route, int propertyCount);

    [MessageLogging(EventId = 11030, Level = LogLevel.Trace, Message = "WebMCP mapped schema property '{toolName}.{propertyName}' to type '{jsonType}' format '{format}'")]
    public static partial IGenericMessage SchemaPropertyMapped(ILogger<T> logger, string toolName, string propertyName, string jsonType, string format);

    [MessageLogging(EventId = 11031, Level = LogLevel.Debug, Message = "WebMCP client API key injection for header '{headerName}': {injected}")]
    public static partial IGenericMessage ClientKeyInjection(ILogger<T> logger, string headerName, bool injected);

    [MessageLogging(EventId = 61007, Level = LogLevel.Warning, Message = "WebMCP tool skipped (unbindable route parameter): '{typeName}' route '{route}' needs '{parameterName}' and the request type has no such property, so the URL could never be built")]
    public static partial IGenericMessage ToolParameterUnbindable(ILogger<T> logger, string typeName, string route, string parameterName);

    [MessageLogging(EventId = 11032, Level = LogLevel.Trace, Message = "WebMCP tool '{name}' takes its '{parameterName}' values from '{parentToolName}' ({parentRoute})")]
    public static partial IGenericMessage ParentListResolved(ILogger<T> logger, string name, string parameterName, string parentToolName, string parentRoute);

    [MessageLogging(EventId = 61005, Level = LogLevel.Warning, Message = "WebMCP omitted schema property '{toolName}.{propertyName}' - CLR type '{clrType}' has no JSON Schema mapping, so an agent cannot supply it")]
    public static partial IGenericMessage SchemaPropertySkipped(ILogger<T> logger, string toolName, string propertyName, string clrType);

    [MessageLogging(EventId = 11033, Level = LogLevel.Debug, Message = "WebMCP registered its tool registry, script generator and settings reader")]
    public static partial IGenericMessage Registered(ILogger<T> logger);

    // Why Information: read once, at startup, and it is what this host exposes to agents.
    [MessageLogging(EventId = 11034, Level = LogLevel.Information, Message = "WebMCP settings read from WebMcp row '{configurationName}': header '{headerName}', client key {servesClientKey}, MCP self address source '{selfAddressSource}'")]
    public static partial IGenericMessage SettingsRead(ILogger<T> logger, string configurationName, string headerName, bool servesClientKey, string selfAddressSource);

    [MessageLogging(EventId = 11035, Level = LogLevel.Debug, Message = "WebMCP script mapped at {path}; its tools are resolved when the host starts")]
    public static partial IGenericMessage ScriptMapped(ILogger<T> logger, string path);

    // Why Information: once per process, and an operator checking what agents can call starts here.
    [MessageLogging(EventId = 11037, Level = LogLevel.Information, Message = "WebMCP serves {toolCount} tool(s) at {path}")]
    public static partial IGenericMessage ToolsResolved(ILogger<T> logger, string path, int toolCount);

    [MessageLogging(EventId = 61015, Level = LogLevel.Warning, Message = "WebMCP tool '{toolName}' skipped (request nests too deep): '{path}' is more than {maxDepth} list(s) and object(s) down, which is as deep as the setting WebMcpToolSchemaMaxDepth allows. Flatten the request or raise the setting")]
    public static partial IGenericMessage SchemaTooDeep(ILogger<T> logger, string toolName, string path, int maxDepth);

    [MessageLogging(EventId = 61016, Level = LogLevel.Warning, Message = "WebMCP tool '{toolName}' skipped (request reaches itself): '{path}' is a {typeName}, which is already being described, so the request has no finite description")]
    public static partial IGenericMessage SchemaCycle(ILogger<T> logger, string toolName, string path, string typeName);

    [MessageLogging(EventId = 61017, Level = LogLevel.Error, Message = "WebMCP cannot describe its tools: the setting WebMcpToolSchemaMaxDepth, how many lists and objects a tool's request may nest, is not set to a positive number")]
    public static partial IGenericMessage SchemaMaxDepthNotSet(ILogger<T> logger);

    [MessageLogging(EventId = 20002, Level = LogLevel.Information,
        Message = "WebMCP tool '{toolName}' refused a call whose arguments do not match its description: {details}",
        ClientMessage = "The arguments for tool '{toolName}' do not match its description: {details}")]
    public static partial IGenericMessage ArgumentsInvalid(ILogger<T> logger, string toolName, string details);

    [MessageLogging(EventId = 11036, Level = LogLevel.Debug, Message = "WebMCP tool '{toolName}' call checked against its description: {argumentCount} argument(s) match")]
    public static partial IGenericMessage ArgumentsChecked(ILogger<T> logger, string toolName, int argumentCount);

    [MessageLogging(EventId = 61018, Level = LogLevel.Error, Message = "WebMCP maps routes, and this host ({hostType}) has no route table")]
    public static partial IGenericMessage NoRouteTable(ILogger<T> logger, string hostType);

    /// <summary>Logs a script that was not served because the settings could not be read.</summary>
    [MessageLogging(EventId = 61019, Level = LogLevel.Error, Message = "WebMCP script {path} was not served, because its settings could not be read: {reason}")]
    public static partial IGenericMessage ScriptNotServed(ILogger<T> logger, string path, string reason);

    [MessageLogging(EventId = 60000, Level = LogLevel.Error, Message = "Required configuration '{key}' is missing from the WebMcp row '{configurationName}'")]
    public static partial IGenericMessage ConfigurationMissing(ILogger<T> logger, string configurationName, string key);

    [MessageLogging(EventId = 60001, Level = LogLevel.Error, Message = "WebMCP is not configured: the WebMcp row '{configurationName}' could not be read")]
    public static partial IGenericMessage NotConfigured(ILogger<T> logger, string configurationName);

    [MessageLogging(EventId = 60002, Level = LogLevel.Error, Message = "No {component} registered, so the WebMcp row cannot be read. A host serving WebMCP references the package that supplies the WebMcp domain's implementation (FdwReferenceHosts.WebMcp.Registration for the reference hosts)")]
    public static partial IGenericMessage NotRegistered(ILogger<T> logger, string component);

    [MessageLogging(EventId = 60004, Level = LogLevel.Error, Message = "The WebMcp row '{configurationName}' is invalid: {reason}")]
    public static partial IGenericMessage ConfigurationInvalid(ILogger<T> logger, string configurationName, string reason);

    [MessageLogging(EventId = 61008, Level = LogLevel.Error, Message = "The WebMcp row '{configurationName}' states SelfBaseAddress '{selfBaseAddress}' and no SelfAddressSource, so it does not say where the host's own address comes from. Name ListeningAddress (the address the process listens on) or FixedAddress (SelfBaseAddress)")]
    public static partial IGenericMessage SelfAddressSourceNotStated(ILogger<T> logger, string configurationName, string selfBaseAddress);

    [MessageLogging(EventId = 61009, Level = LogLevel.Error, Message = "The WebMcp row '{configurationName}' names SelfAddressSource '{source}', and no source answers to it. The sources are ListeningAddress and FixedAddress; the request's Host header, which the caller controls, is never one")]
    public static partial IGenericMessage SelfAddressSourceUnknown(ILogger<T> logger, string configurationName, string source);

    [MessageLogging(EventId = 61010, Level = LogLevel.Error, Message = "The WebMcp row '{configurationName}' names SelfAddressSource 'FixedAddress' and states no SelfBaseAddress, so the fixed address it chose is missing")]
    public static partial IGenericMessage FixedSelfAddressMissing(ILogger<T> logger, string configurationName);

    [MessageLogging(EventId = 61011, Level = LogLevel.Error, Message = "The WebMcp row '{configurationName}' names SelfAddressSource '{source}', which does not read SelfBaseAddress, and also states SelfBaseAddress '{selfBaseAddress}'. Leave SelfBaseAddress empty, or name FixedAddress to use it")]
    public static partial IGenericMessage SelfBaseAddressNotRead(ILogger<T> logger, string configurationName, string source, string selfBaseAddress);

    [MessageLogging(EventId = 61012, Level = LogLevel.Error, Message = "WebMcp self address source 'ListeningAddress' cannot read this host's listening addresses: its server ({serverType}) exposes no address list. State FixedAddress instead")]
    public static partial IGenericMessage ServerAddressesUnavailable(ILogger<T> logger, string serverType);

    [MessageLogging(EventId = 61013, Level = LogLevel.Error, Message = "WebMcp self address source 'ListeningAddress' found no address this host can call itself on. The process listens on [{addresses}]; an address is usable when it is an absolute http or https address on a named host or a specific IP, not a wildcard (0.0.0.0, [::], +, *)")]
    public static partial IGenericMessage NoUsableListeningAddress(ILogger<T> logger, string addresses);

    [MessageLogging(EventId = 61014, Level = LogLevel.Error, Message = "WebMcp self address source 'ListeningAddress' found more than one address this host could call itself on: [{addresses}]. None is picked: listen on one address, or state FixedAddress")]
    public static partial IGenericMessage ListeningAddressAmbiguous(ILogger<T> logger, string addresses);
}
