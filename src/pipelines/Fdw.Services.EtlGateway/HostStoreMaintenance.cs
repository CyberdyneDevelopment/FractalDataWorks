using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.EtlGateway;

/// <summary>Who may maintain a data store the host declares (FDW-10466).</summary>
/// <remarks>
/// Such a store holds rows of every tenant, and its database may have no row-level security, so a role held in one tenant is not enough. A tenant run
/// has no claims, so <see cref="ServerWriters"/> does not recognize one of the global tenant; here its type and its tenant are read.
/// </remarks>
public static class HostStoreMaintenance
{
    /// <summary>Checks a caller.</summary>
    /// <param name="caller">The caller, or <see langword="null"/> when there is none.</param>
    /// <returns>
    /// <see langword="true"/> for a caller or a tenant run acting in the global tenant, and for a system context that works for no tenant.
    /// </returns>
    public static bool May(IAuthenticationContext? caller) =>
        ServerWriters.May(caller)
        || (caller is TenantRunAuthenticationContext { ActiveTenantId: { } tenant } && tenant == AuthConstants.GlobalTenantId);

    /// <summary>The reason of a refusal, the same for a command, a run and a save.</summary>
    /// <param name="dataStore">The data store.</param>
    /// <returns>The reason.</returns>
    public static string Refusal(string dataStore) =>
        $"data store '{dataStore}' belongs to the platform and holds rows of every tenant, so only the global tenant may maintain it";
}
