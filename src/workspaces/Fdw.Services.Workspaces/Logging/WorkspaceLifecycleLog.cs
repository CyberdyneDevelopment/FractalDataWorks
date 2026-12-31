using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>
/// MessageLogging for creating and deleting a workspace together with its own permissions (FDW-937).
/// </summary>
/// <remarks>Declared here, beside the permissions service, so the endpoint packages log through it.</remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceLifecycleLog<T>
{
}
