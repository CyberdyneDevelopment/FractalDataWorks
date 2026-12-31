namespace Fdw.Web.Http.Authentication;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.Http.Authentication.Logging;
using Microsoft.Extensions.Logging;

/// <summary>
/// A delegating handler that attaches a bearer token to outgoing HTTP requests
/// and retries once with a refreshed token on 401 Unauthorized responses. A request whose token could not be obtained is not sent.
/// </summary>
public sealed class RetryingBearerTokenHandler : DelegatingHandler
{
    private readonly IAccessTokenProvider _tokenProvider;
    private readonly ITokenRefreshHandler _refreshHandler;
    private readonly IAuthExpirationNotifier? _expirationNotifier;
    private readonly ILogger<RetryingBearerTokenHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RetryingBearerTokenHandler"/> class.
    /// </summary>
    /// <param name="tokenProvider">The access token provider.</param>
    /// <param name="refreshHandler">The token refresh handler.</param>
    /// <param name="expirationNotifier">The optional session expiration notifier.</param>
    /// <param name="logger">The logger.</param>
    public RetryingBearerTokenHandler(
        IAccessTokenProvider tokenProvider,
        ITokenRefreshHandler refreshHandler,
        IAuthExpirationNotifier? expirationNotifier,
        ILogger<RetryingBearerTokenHandler> logger)
    {
        _tokenProvider = tokenProvider;
        _refreshHandler = refreshHandler;
        _expirationNotifier = expirationNotifier;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.PathAndQuery ?? string.Empty;

        await Attach(request, path, cancellationToken).ConfigureAwait(false);

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized && _refreshHandler.CanRefresh)
        {
            BearerTokenLog<RetryingBearerTokenHandler>.UnauthorizedRefreshAttempt(_logger, path);

            var refreshed = await _refreshHandler.TryRefresh(cancellationToken).ConfigureAwait(false);

            if (refreshed)
            {
                BearerTokenLog<RetryingBearerTokenHandler>.TokenRefreshedRetrying(_logger, path);

                response.Dispose();

                using var retryRequest = CloneHttpRequestMessage(request);
                await Attach(retryRequest, path, cancellationToken).ConfigureAwait(false);

                response = await base.SendAsync(retryRequest, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                BearerTokenLog<RetryingBearerTokenHandler>.TokenRefreshFailed(_logger, path);

                if (_expirationNotifier is not null)
                {
                    await _expirationNotifier.NotifySessionExpired(cancellationToken).ConfigureAwait(false);
                    BearerTokenLog<RetryingBearerTokenHandler>.SessionExpiredNotificationSent(_logger, path);
                }
            }
        }

        return response;
    }

    // Puts the provider's token on the request. A failure or a cancel of the provider stops the request.
    private async Task Attach(HttpRequestMessage request, string path, CancellationToken cancellationToken)
    {
        Result<string> token;
        try
        {
            token = await _tokenProvider.GetAccessToken(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            BearerTokenLog<RetryingBearerTokenHandler>.TokenAttachmentError(_logger, ex, path);
            throw;
        }

        if (token.IsCancelled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new AccessTokenNotObtainedException(token.PassUp());
        }

        if (!token.HasSucceeded(out var value))
            throw new AccessTokenNotObtainedException(token.Caused(BearerTokenLog<RetryingBearerTokenHandler>.TokenNotObtained(_logger, path, token.CurrentMessage ?? string.Empty)).PassUp());

        if (string.IsNullOrEmpty(value))
        {
            BearerTokenLog<RetryingBearerTokenHandler>.NoTokenAvailable(_logger, path);
            return;
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value);
        BearerTokenLog<RetryingBearerTokenHandler>.TokenAttached(_logger, path);
    }

    private static HttpRequestMessage CloneHttpRequestMessage(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version,
        };

        if (request.Content is not null)
        {
            clone.Content = request.Content;
        }

        foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

#if NET5_0_OR_GREATER
        foreach (KeyValuePair<string, object?> option in request.Options)
        {
            clone.Options.TryAdd(option.Key, option.Value);
        }
#endif

        return clone;
    }
}
