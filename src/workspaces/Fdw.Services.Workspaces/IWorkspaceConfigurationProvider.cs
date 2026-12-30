using Fdw.Configuration;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads and writes workspace configurations.
/// </summary>
/// <remarks>
/// A caller that wants one workspace's members reads the workspace and walks it, rather than asking a provider for a
/// filtered slice — the aggregate the provider returns is already navigable. A caller that needs several workspaces reads them
/// in one set (<see cref="Get(IReadOnlyCollection{Guid}, int, ConfigurationReadOptions, CancellationToken)"/>), never one at a time.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceConfigurationProvider

    : IDomainConfigurationProvider<IWorkspaceImplementationConfiguration>,
      IDomainMemberPageProvider<IWorkspaceImplementationConfiguration>,
      IDomainRecordProvider<DomainConfiguration>
{
    /// <summary>Updates a workspace and makes further writes of its configuration store in the same unit of work (FDW-8121): all are made, or none.</summary>
    /// <param name="record">The workspace to write.</param>
    /// <param name="domain">The domain the workspace belongs to.</param>
    /// <param name="implementationName">The workspace's implementation.</param>
    /// <param name="name">The workspace's name.</param>
    /// <param name="alongside">The further writes, made into the unit it is given. It runs after the workspace is written; its failure abandons both.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success once the unit is committed; otherwise the first failure, with nothing written.</returns>
    Task<Result> UpdateAlongside(
        IWorkspaceImplementationConfiguration record, string domain, string implementationName, string name,
        Func<ConfigurationWriteScope, CancellationToken, Task<Result>> alongside, CancellationToken cancellationToken = default);

    /// <summary>Reads the workspaces with these Ids, composed, in the same statements for each key chunk of them, never one at a time (FDW-8015).</summary>
    /// <param name="ids">The workspaces' durable Ids, any number: they are read the gateway's key chunk at a time.</param>
    /// <param name="levels">How many levels of children to read.</param>
    /// <param name="options">Whether the members another domain supplies are filled.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The workspaces found, read as the caller: one the caller cannot see, or that is not there, is absent.</returns>
    Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> Get(
        IReadOnlyCollection<Guid> ids, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default);
}
