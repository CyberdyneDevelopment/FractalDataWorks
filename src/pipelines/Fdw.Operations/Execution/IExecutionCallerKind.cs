using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>A kind of caller, and what that kind reaches (FDW-8429). The first kind in <see cref="Precedence"/> order that a caller is decides.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IExecutionCallerKind : ITypeOption<int, ExecutionCallerKindBase>
{
    /// <summary>Gets the kind's place in the order the kinds are tried in: the lowest first.</summary>
    int Precedence { get; }

    /// <summary>Whether a caller is of this kind.</summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    bool Is(IAuthenticationContext? caller);

    /// <summary>The tenants whose execution items a caller of this kind reads.</summary>
    /// <param name="caller">The caller.</param>
    /// <param name="facts">Reads the settings and memberships.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope, or the failure of a read it depends on.</returns>
    Task<Result<ExecutionTenantScope>> ItemsToRead(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default);

    /// <summary>The tenants whose execution items a caller of this kind changes.</summary>
    /// <param name="caller">The caller.</param>
    /// <param name="facts">Reads the settings and memberships.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope, or the failure of a read it depends on.</returns>
    Task<Result<ExecutionTenantScope>> ItemsToChange(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default);

    /// <summary>The tenants whose other operational rows a caller of this kind reaches.</summary>
    /// <param name="caller">The caller.</param>
    /// <param name="facts">Reads the settings and memberships.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope, or the failure of a read it depends on.</returns>
    Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default);
}
