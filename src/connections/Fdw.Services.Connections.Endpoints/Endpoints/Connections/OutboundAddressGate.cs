using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Decides whether a caller may save or test a connection, by whether the platform administrator allows the addresses it would call (FDW-9221).
/// </summary>
/// <remarks>
/// A connection that calls an http or https address the caller stated makes the host call it from the host's own network position, so the
/// platform administrator's list of allowed addresses decides which the host may call. The connection's type states the addresses
/// (<see cref="IConnectionType.AddressesCalled"/>); a type that cannot is a refusal, never "none". The client the connection makes asks the list
/// again where it connects, so a connection saved before the list existed is refused when it is used.
/// </remarks>
public static class OutboundAddressGate
{
    /// <summary>Admits or refuses saving or testing <paramref name="connection"/>.</summary>
    /// <param name="connectionType">The connection's type, which states the addresses it would call.</param>
    /// <param name="connection">The connection configuration being saved or tested.</param>
    /// <param name="policy">The platform administrator's list of allowed addresses.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Ends the read of the list.</param>
    /// <returns>
    /// Success when every address the connection would call is listed; <c>OutboundAddressNotAllowed</c> for the first that is not or when none is
    /// listed; or the type's <c>CalledAddressesUndetermined</c> failure when it cannot say.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Admit(
        IConnectionType connectionType,
        IConnectionImplementationConfiguration connection,
        IOutboundAddressPolicy policy,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var called = connectionType.AddressesCalled(connection, logger);
        if (called.IsNone) return Result.Succeeded();
        if (!called.HasSucceeded(out var calledValue))
            return called.PassUp();

        foreach (var address in calledValue ?? [])
        {
            var allowed = await policy.Check(address, cancellationToken).ConfigureAwait(false);
            if (!allowed.IsSuccess)
                return allowed;
        }

        return Result.Succeeded();
    }
}
