using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.TypeCollections.Escalation;

/// <summary>
/// Interface for the type of an escalation level's recipients.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEscalationRecipientType : ITypeOption<int, EscalationRecipientTypeBase>
{
    /// <summary>
    /// Admits a recipient of this type only when the host may send to it (FDW-9245): a mailbox is judged by its domain, a webhook by its
    /// address, and a key that names an incident service is no address at all.
    /// </summary>
    /// <param name="recipient">The recipient text a caller stated.</param>
    /// <param name="addresses">The platform administrator's list of the addresses the host may call.</param>
    /// <param name="domains">The platform administrator's list of the recipient domains the host may send to.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the host may send to the recipient; otherwise the coded refusal.</returns>
    Task<Result> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default);
}
