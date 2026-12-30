using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Abstractions.TypeCollections.Escalation;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Escalation;

/// <summary>
/// Admits an escalation policy only when the host may send to every recipient of every level (FDW-9245).
/// </summary>
/// <remarks>
/// Each recipient is judged by its own type (<see cref="IEscalationRecipientType.Admit"/>): a mailbox by its domain against the platform
/// administrator's <c>AllowedRecipientDomains</c>, a webhook by its address against <c>AllowedOutboundAddresses</c>, an integration key not at
/// all. An enabled policy is judged; a disabled policy sends nothing, so it is not, and enabling it judges it. A recipient of a type the
/// collection does not hold is refused: a recipient no type can judge is never sent to.
/// </remarks>
public static class EscalationRecipientAdmission
{
    /// <summary>Refuses the policy when the host may not send to one of its recipients.</summary>
    /// <param name="policy">The policy as it would be stored.</param>
    /// <param name="addresses">The platform administrator's list of the addresses the host may call.</param>
    /// <param name="domains">The platform administrator's list of the recipient domains the host may send to.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the policy is disabled or every recipient is allowed; otherwise the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Admit(
        IEscalationPolicy policy,
        IOutboundAddressPolicy addresses,
        IRecipientDomainPolicy domains,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!policy.IsEnabled)
            return Result.Succeeded();

        foreach (var level in policy.Levels)
        {
            foreach (var recipient in level.Recipients)
            {
                var admitted = await EscalationRecipientTypes.ByName(recipient.RecipientType)
                    .Admit(recipient.Recipient, addresses, domains, logger, cancellationToken).ConfigureAwait(false);
                if (!admitted.IsSuccess)
                    return admitted;
            }
        }

        return Result.Succeeded();
    }
}
