using System.Net.Http;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.Clients.Abstractions.Tests;

/// <summary>
/// FDW-6063: a call its caller cancels returns a cancelled result, not the failure ClientLog.UnexpectedError (91001) the catch-all made of
/// it. A cancel HttpClient raises itself while the caller's token is live (its own timeout) is not the caller's cancel and stays a failure.
/// </summary>
public sealed class CallerCancelTests
{
    private static readonly Uri BaseUri = new("https://test.example.com/");

    // The caller's token is already cancelled; the handler would answer if it were reached, so only the token can stop the call.
    private static TestApiClient Client(MockHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BaseUri }, Mock.Of<ILogger<ApiClientBase>>());

    private static MockHttpMessageHandler WaitsForTheToken() =>
        new(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        });

    private static CancellationToken Cancelled() => new(canceled: true);

    private static void ShouldBeTheCallersCancel(Result result)
    {
        result.IsCancelled.ShouldBeTrue();
        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Id.ShouldBe(CancelledResult.ResultCode);
        result.FailureResultCode().ShouldBeNull();
        result.Messages.ShouldContain(m => m.Code != null && m.Code.EndsWith("-11003", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task EveryCallTheCallerCancelsReturnsCancelled()
    {
        var sut = Client(WaitsForTheToken());
        var token = Cancelled();
        var model = new TestModel { Name = "x", Value = 1 };

        ShouldBeTheCallersCancel((await sut.Get<TestModel>("api/items/1", token)).WithoutValue());
        ShouldBeTheCallersCancel((await sut.GetList<TestModel>("api/items", token)).WithoutValue());
        ShouldBeTheCallersCancel((await sut.Post<TestModel, TestModel>("api/items", model, token)).WithoutValue());
        ShouldBeTheCallersCancel(await sut.Post("api/items", model, token));
        ShouldBeTheCallersCancel(await sut.Post("api/items/run", token));
        ShouldBeTheCallersCancel((await sut.PostWithResponse<TestModel>("api/items/run", token)).WithoutValue());
        ShouldBeTheCallersCancel(await sut.Patch("api/items/1", model, token));
        ShouldBeTheCallersCancel((await sut.Patch<TestModel, TestModel>("api/items/1", model, token)).WithoutValue());
        ShouldBeTheCallersCancel(await sut.Delete("api/items/1", token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACancelWhileTheCallIsWaitingReturnsCancelled()
    {
        using var source = new CancellationTokenSource();
        var sut = Client(WaitsForTheToken());

        var call = sut.Post("api/items/run", source.Token);
        await source.CancelAsync();

        ShouldBeTheCallersCancel(await call);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACancelTheCallerDidNotAskForStaysAFailure()
    {
        // HttpClient's own timeout throws TaskCanceledException while the caller's token is live: a timeout the system imposed is never
        // reported as cancelled.
        var sut = Client(new MockHttpMessageHandler((_, _) => throw new TaskCanceledException("The request timed out")));

        var result = await sut.Post("api/items/run", TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.FailureResultCode().ShouldBe(91001);
    }
}
