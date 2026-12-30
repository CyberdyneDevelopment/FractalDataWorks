namespace Fdw.Web.Http.Authentication;

using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

/// <summary>
/// Abstracts how access tokens are obtained for HTTP requests.
/// </summary>
public interface IAccessTokenProvider
{
    /// <summary>
    /// Gets the current access token.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The access token. A None when no token is configured or there is no caller: the request is sent without one. A failure or a cancel when a token
    /// could not be obtained: the request is not sent.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<string>> GetAccessToken(CancellationToken cancellationToken = default);
}
