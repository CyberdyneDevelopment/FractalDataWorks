namespace Fdw.Services.Connections;

/// <summary>
/// Present in a host's services when its Register added the connection health monitor (FDW-9498), so its Initialize asks for what the monitor needs: the host's own
/// record of what its Register did, never a flag shared by every host built in the process (FDW-9929).
/// </summary>
internal sealed class ConnectionHealthMonitorRegistered
{
}
