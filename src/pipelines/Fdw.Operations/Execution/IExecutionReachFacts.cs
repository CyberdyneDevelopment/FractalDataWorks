using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>What a kind of caller asks about before it says what it reaches (FDW-8429).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IExecutionReachFacts
{
    /// <summary>Whether a widening setting is on: the server setting row when there is one, else the value the host declares.</summary>
    /// <param name="setting">The setting.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether it is on; a failure when the row cannot be read or states neither true nor false.</returns>
    Task<Result<bool>> IsOn(IExecutionReachSetting setting, CancellationToken cancellationToken = default);

    /// <summary>A setting's value as text: the server setting row when it is active, else the value the host declares (FDW-8428).</summary>
    /// <param name="setting">The setting's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text; a failure when the row cannot be read, or none states a value.</returns>
    Task<Result<string>> ValueOf(string setting, CancellationToken cancellationToken = default);

    /// <summary>Whether the caller's principal holds a current membership in the global tenant, the database's own test of acting in it.</summary>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether it is a member; a failure when the memberships cannot be read.</returns>
    Task<Result<bool>> HoldsGlobalMembership(IAuthenticationContext caller, CancellationToken cancellationToken = default);
}
