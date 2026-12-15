using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// Says whether founding a tenant or an organization makes a default workspace (FDW-4599).
/// </summary>
public interface IWorkspaceFoundingPolicy
{
    /// <summary>Reads the setting <see cref="WorkspaceFoundingOption.FoundingMakesDefaultWorkspace"/>.</summary>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The value; a coded failure when no settings row, host or option states it.</returns>
    /// <remarks>Awaited since FDW-9091: the answer is read from the settings, a read of the configuration store.</remarks>
    Task<IGenericResult<bool>> FoundingMakesDefaultWorkspace(CancellationToken cancellationToken = default);
}
