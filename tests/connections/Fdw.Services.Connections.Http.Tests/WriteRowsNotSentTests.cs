using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Http.Abstractions;
using Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions;
using Fdw.Services.Connections.Http.Protocols;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Http.Tests;

/// <summary>
/// FDW-10328: no HTTP protocol here puts a write's filter in its request, so a delete or an update limited to some rows is refused with a code
/// and never sent to the whole resource.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class WriteRowsNotSentTests
{
    private const string RowsNotSent = "HTTP-21022";

    /// <summary>One protocol of each base class, and every REST one.</summary>
    public static TheoryData<IHttpProtocol> Protocols() => new()
    {
        new RestProtocol(),
        new JsonApiProtocol(),
        new ODataProtocol(),
        new GraphQLProtocol(),
        new Soap11Protocol(),
        new Soap12Protocol(),
    };

    private static readonly HttpProtocolContext Context = new(
        new Mock<IGenericConfiguration>().Object,
        NullLoggerFactory.Instance,
        null,
        null,
        null);

    private static IStorageContainer Teams()
    {
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("Teams");
        container.Setup(c => c.Path).Returns(Mock.Of<IPath>(p => p.PathValue == "teams"));
        return container.Object;
    }

    private static FilterExpression TeamFive() =>
        new() { Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.Equal, Value = 5 } };

    [Theory]
    [MemberData(nameof(Protocols), DisableDiscoveryEnumeration = true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteWithAFilterIsRefused(IHttpProtocol protocol)
    {
        var translated = await protocol.Translate(new DeleteCommand { Filter = TeamFive() }, Teams(), Context, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe(RowsNotSent);
        translated.Messages[^1].Message.ShouldContain("filter");
    }

    [Theory]
    [MemberData(nameof(Protocols), DisableDiscoveryEnumeration = true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUpdateWithAFilterIsRefused(IHttpProtocol protocol)
    {
        var update = new UpdateCommand<object>(new { Id = 5, Name = "Jets" }) { Filter = TeamFive() };

        var translated = await protocol.Translate(update, Teams(), Context, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe(RowsNotSent);
    }

    [Theory]
    [MemberData(nameof(Protocols), DisableDiscoveryEnumeration = true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteThatFlagsRowsIsRefusedAndNotSentAsAPlainDelete(IHttpProtocol protocol)
    {
        var flags = new Mock<IDeleteScopeCommand>();
        flags.Setup(c => c.CommandType).Returns("Delete");
        flags.Setup(c => c.FlagsRows).Returns(true);

        var translated = await protocol.Translate(flags.Object, Teams(), Context, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe(RowsNotSent);
        translated.Messages[^1].Message.ShouldContain("soft delete");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteOfEveryRowIsSent()
    {
        var translated = await new RestProtocol().Translate(
            new DeleteCommand { AllRows = true }, Teams(), Context, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().ShouldNotBeNull().Method.ShouldBe(HttpMethod.Delete);
        translated.ShouldHaveSucceeded().RequestUri!.ToString().ShouldBe("teams");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadWithAFilterStillSendsIt()
    {
        var translated = await new RestProtocol().Translate(
            new QueryCommand<object> { Filter = TeamFive() }, Teams(), Context, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().ShouldNotBeNull().RequestUri!.ToString().ShouldContain("Id");
    }
}
