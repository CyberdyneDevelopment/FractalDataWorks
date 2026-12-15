using System.Net.Http;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.Clients.Abstractions.Tests;

/// <summary>
/// FDW-9244: a request the allowed-address handler refuses (FDW-9298's API clients, FDW-9221's list) is answered by every verb with the refusal's own result,
/// so its code and status reach the caller, and not as an HTTP failure carrying the exception's text.
/// </summary>
public sealed class ApiClientRefusalKeepsItsCodeTests
{
    private static readonly IGenericResult Refusal = GenericResult.Failure(
        ServicesResultCodes.ByName("OutboundAddressNotAllowed"), ResultDetails.Create("address", "http://peer.example:80/"));

    private static TestApiClient Client(Exception failure) =>
        new(new HttpClient(new MockHttpMessageHandler((_, _) => throw failure)) { BaseAddress = new Uri("http://peer.example:80/") }, Mock.Of<ILogger<ApiClientBase>>());

    private static TestApiClient Refused() => Client(new OutboundAddressRefusedException(Refusal));

    [Fact]
    public async Task AGetAnswersWithTheRefusalsCode()
        => (await Refused().Get<TestModel>("things/1", TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);

    [Fact]
    public async Task APostWithABodyAnswersWithTheRefusalsCode()
    {
        (await Refused().Post<TestModel, TestModel>("things", new TestModel(), TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
        (await Refused().Post("things", new TestModel(), TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
    }

    [Fact]
    public async Task APostWithNoBodyAnswersWithTheRefusalsCode()
    {
        (await Refused().Post("things/1/run", TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
        (await Refused().PostWithResponse<TestModel>("things/1/run", TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
    }

    [Fact]
    public async Task APatchAndADeleteAnswerWithTheRefusalsCode()
    {
        (await Refused().Patch<TestModel, TestModel>("things/1", new TestModel(), TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
        (await Refused().Delete("things/1", TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
    }

    [Fact]
    public async Task ARefusalTheHttpStackWrappedAnswersWithTheRefusalsCode()
    {
        var wrapped = Client(new HttpRequestException("connect failed", new OutboundAddressRefusedException(Refusal)));

        (await wrapped.Get<TestModel>("things/1", TestContext.Current.CancellationToken)).Code.ShouldBeSameAs(Refusal.Code);
    }

    [Fact]
    public async Task AFailureThatIsNotARefusalIsStillAnHttpFailure()
    {
        var result = await Client(new HttpRequestException("Connection refused")).Get<TestModel>("things/1", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldNotBeSameAs(Refusal.Code);
    }
}
