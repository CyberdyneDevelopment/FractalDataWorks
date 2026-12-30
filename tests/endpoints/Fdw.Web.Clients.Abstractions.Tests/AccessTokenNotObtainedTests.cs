using System.Net;
using System.Net.Http;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Web.Http.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Clients.Abstractions.Tests;

/// <summary>
/// FDW-10743: a request whose token could not be obtained is not sent, and the caller of the client gets the token's own failure. A request with no token
/// configured is sent without one.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class AccessTokenNotObtainedTests
{
    private const string TokenCode = "TEST-41001";

    private sealed class Tokens(params Result<string>[] answers) : IAccessTokenProvider
    {
        private int _asked;

        public Task<Result<string>> GetAccessToken(CancellationToken cancellationToken = default) => Task.FromResult(answers[_asked++]);
    }

    private sealed class ThrowingTokens : IAccessTokenProvider
    {
        public Task<Result<string>> GetAccessToken(CancellationToken cancellationToken = default) => throw new InvalidOperationException("the provider broke");
    }

    private sealed class Refresh : ITokenRefreshHandler
    {
        public bool CanRefresh => true;

        public Task<bool> TryRefresh(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private readonly List<string?> _sent = [];
    private HttpStatusCode _answer = HttpStatusCode.OK;

    private static Result<string> NotObtained() => Failure.From(new GenericMessage(MessageSeverity.Error, "the sign-in was ended", TokenCode));

    private TestApiClient Client(bool retrying, IAccessTokenProvider tokens)
    {
        var target = new MockHttpMessageHandler((request, _) =>
        {
            _sent.Add(request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage(_answer));
        });
        DelegatingHandler handler = retrying
            ? new RetryingBearerTokenHandler(tokens, new Refresh(), expirationNotifier: null, NullLogger<RetryingBearerTokenHandler>.Instance) { InnerHandler = target }
            : new BearerTokenHandler(tokens, NullLogger<BearerTokenHandler>.Instance) { InnerHandler = target };
        return new TestApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://peer.example:80/") }, Mock.Of<ILogger<ApiClientBase>>());
    }

    private Task<Result> Send(bool retrying, IAccessTokenProvider tokens)
        => Client(retrying, tokens).Delete("things/1", TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedTokenIsAnsweredWithItsOwnCodeAndTheRequestIsNotSent(bool retrying)
    {
        var result = await Send(retrying, new Tokens(NotObtained()));

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(TokenCode);
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the sign-in was ended");
        _sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelledTokenIsAnsweredAsACancelAndTheRequestIsNotSent(bool retrying)
    {
        var result = await Send(retrying, new Tokens(Cancelled.From(new GenericMessage("the request was stopped"))));

        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProviderThatThrowsStopsTheRequest(bool retrying)
    {
        var result = await Send(retrying, new ThrowingTokens());

        result.IsFailure.ShouldBeTrue();
        _sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoTokenConfiguredSendsTheRequestWithoutOne(bool retrying)
    {
        var result = await Send(retrying, new Tokens(Result<string>.NoValue()));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldBe([null]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnObtainedTokenIsAttached(bool retrying)
    {
        var result = await Send(retrying, new Tokens(Result<string>.Succeeded("issued")));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldBe(["Bearer issued"]);
    }

    [Fact]
    public async Task AFailedTokenAfterARefreshStopsTheSecondRequest()
    {
        _answer = HttpStatusCode.Unauthorized;

        var result = await Send(retrying: true, new Tokens(Result<string>.Succeeded("old"), NotObtained()));

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(TokenCode);
        _sent.ShouldBe(["Bearer old"]);
    }

    [Fact]
    public async Task ARefreshedTokenIsAttachedToTheSecondRequest()
    {
        _answer = HttpStatusCode.Unauthorized;

        await Send(retrying: true, new Tokens(Result<string>.Succeeded("old"), Result<string>.Succeeded("new")));

        _sent.ShouldBe(["Bearer old", "Bearer new"]);
    }
}
