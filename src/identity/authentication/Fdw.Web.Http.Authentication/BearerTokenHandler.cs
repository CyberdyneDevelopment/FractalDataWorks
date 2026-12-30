namespace Fdw.Web.Http.Authentication;

using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.Http.Authentication.Logging;
using Microsoft.Extensions.Logging;

/// <summary>
/// A delegating handler that attaches a bearer token to outgoing HTTP requests. A request whose token could not be obtained is not sent.
/// </summary>
public sealed class BearerTokenHandler : DelegatingHandler
{
    private readonly IAccessTokenProvider _tokenProvider;
    private readonly ILogger<BearerTokenHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BearerTokenHandler"/> class.
    /// </summary>
    /// <param name="tokenProvider">The access token provider.</param>
    /// <param name="logger">The logger.</param>
    public BearerTokenHandler(
        IAccessTokenProvider tokenProvider,
        ILogger<BearerTokenHandler> logger)
    {
        _tokenProvider = tokenProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        await Attach(request, request.RequestUri?.PathAndQuery ?? string.Empty, cancellationToken).ConfigureAwait(false);

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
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
            BearerTokenLog<BearerTokenHandler>.TokenAttachmentError(_logger, ex, path);
            throw;
        }

        if (token.IsCancelled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new AccessTokenNotObtainedException(token.PassUp());
        }

        if (!token.HasSucceeded(out var value))
            throw new AccessTokenNotObtainedException(token.Caused(BearerTokenLog<BearerTokenHandler>.TokenNotObtained(_logger, path, token.CurrentMessage ?? string.Empty)).PassUp());

        if (string.IsNullOrEmpty(value))
        {
            BearerTokenLog<BearerTokenHandler>.NoTokenAvailable(_logger, path);
            return;
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value);
        BearerTokenLog<BearerTokenHandler>.TokenAttached(_logger, path);
    }
}
