using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Outbound;

/// <summary>
/// Decides whether the host may send a message to a recipient a caller stated (FDW-9245).
/// </summary>
/// <remarks>
/// A recipient is an address of the form local-part@domain. The platform administrator's server setting
/// <c>AllowedRecipientDomains</c> lists the domains; a recipient is allowed when its domain is listed. A caller of this policy never decides
/// for itself: a message is sent to a recipient only after this policy has answered success for it.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRecipientDomainPolicy
{
    /// <summary>Decides whether the host may send to <paramref name="recipient"/>.</summary>
    /// <param name="recipient">The recipient a caller stated, an address of the form local-part@domain.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the recipient's domain is listed; a coded failure when it is not, when none is listed, when the recipient is not an address or when the list cannot be read.</returns>
    Task<Result> Check(string recipient, CancellationToken cancellationToken = default);
}
