using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.ServiceTypes;

namespace Fdw.Services.DataVault.Abstractions;

/// <summary>
/// Provider for configured data vault instances.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataVaultProvider : IDomainServiceProvider<IDataVault, IDataVaultImplementationConfiguration>
{
    /// <summary>
    /// Gets a vault matching the supplied typed request (Id and/or Name).
    /// An empty request (neither Id nor Name) is a structured failure.
    /// </summary>
    /// <param name="request">The typed vault lookup request.</param>
    /// <param name="cancellationToken">Propagated cancellation token.</param>
    Task<Result<IDataVault>> Get(DataVaultRequest request, CancellationToken cancellationToken = default);
}
