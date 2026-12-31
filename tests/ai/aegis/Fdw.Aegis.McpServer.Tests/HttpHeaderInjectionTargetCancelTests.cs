using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis.Abstractions;
using Fdw.Aegis.Targets;
using Fdw.Results;
using Fdw.Services.SecretManagers;

namespace Fdw.Aegis.McpServer.Tests;

/// <summary>
/// FDW-6066: an injection its caller cancelled comes back as a cancelled result, not as an exception thrown at the caller. A cancellation the
/// caller did not ask for (HttpClient's own timeout) is a failed injection (71001). Every stand-in is strict.
/// </summary>
public sealed class HttpHeaderInjectionTargetCancelTests
{
    private sealed class ThrowingHandler(Exception thrown) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(thrown);
    }

    private static HttpHeaderInjectionTarget TargetWhoseCallThrows(Exception thrown, out HttpClient client)
    {
        client = new HttpClient(new ThrowingHandler(thrown)) { BaseAddress = new Uri("http://downstream.invalid/") };
        var factory = new Mock<IHttpClientFactory>(MockBehavior.Strict);
        factory.Setup(f => f.CreateClient("Downstream")).Returns(client);
        return new HttpHeaderInjectionTarget(factory.Object);
    }

    private static ApprovalRequest Request() => new()
    {
        CorrelationId = Guid.NewGuid(),
        ConnectionName = "Downstream",
        CommandName = "ReadThing",
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnInjectionItsCallerCancelledComesBackCancelled()
    {
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        using var secret = new SecretValue("Token", "abc123");

        var target = TargetWhoseCallThrows(new OperationCanceledException(caller.Token), out var client);
        using (client)
        {
            var result = await target.Inject(Request(), secret, caller.Token);

            result.IsCancelled.ShouldBeTrue();
            result.HasSucceeded(out _).ShouldBeFalse();
            result.IsFailure.ShouldBeFalse();
            result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACancellationTheCallerDidNotAskForIsAFailedInjection()
    {
        using var secret = new SecretValue("Token", "abc123");

        var target = TargetWhoseCallThrows(new TaskCanceledException("HttpClient.Timeout elapsed"), out var client);
        using (client)
        {
            var result = await target.Inject(Request(), secret, TestContext.Current.CancellationToken);

            result.IsCancelled.ShouldBeFalse();
            result.IsFailure.ShouldBeTrue();
            result.ResultCode().ShouldBe(71001);
        }
    }
}
