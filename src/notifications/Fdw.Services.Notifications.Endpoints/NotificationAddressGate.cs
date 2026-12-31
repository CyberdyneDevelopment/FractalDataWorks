using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Endpoints;

/// <summary>
/// Admits a notification channel only when every address it would call is one the platform administrator allows (FDW-9245).
/// </summary>
/// <remarks>
/// One gate for every route that writes a channel (create and set settings), and the same check the client of the channel makes where it
/// connects. The channel type states the addresses (<see cref="INotificationType.AddressesCalled"/>); the gate asks the platform
/// administrator's list about each one and refuses with the list's own coded failure.
/// </remarks>
public static class NotificationAddressGate
{
    /// <summary>Refuses the channel when one of the addresses it would call is not allowed.</summary>
    /// <param name="notificationType">The channel's type.</param>
    /// <param name="configuration">The channel's configuration as it would be stored.</param>
    /// <param name="policy">The platform administrator's list of allowed addresses.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when every address is allowed or the channel calls none; otherwise the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Admit(
        INotificationType notificationType,
        INotificationImplementationConfiguration configuration,
        IOutboundAddressPolicy policy,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var called = notificationType.AddressesCalled(configuration, logger);
        if (called.IsNone)
            return Result.Succeeded();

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
