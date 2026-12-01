using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Http.Protocols;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Http.Tests;

/// <summary>FDW-8143: a request reads one resource, so a query or a write that reads another container is refused with a code, never sent without it.</summary>
public sealed class RelatedReadRefusalTests
{
    private static IStorageContainer Container()
    {
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("customers");
        return container.Object;
    }

    private static RelatedRowsFilter Related() => new() { TargetContainerName = "Description", KeyConditions = [("Id", "ThingId")] };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AQueryWithAGatheredJoinIsRefused()
    {
        var query = new QueryCommand<object>
        {
            Joins =
            [
                new JoinExpression
                {
                    TargetContainerName = "Description",
                    JoinType = "Left",
                    JoinConditions = [("Id", "ThingId")],
                    Gathered = new GatheredRows { Alias = "OwnDescription", OrderField = "Ordinal", TextField = "Text" },
                },
            ],
        };

        var translated = await new RestProtocol().Translate(query, Container(), default, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe("HTTP-21014");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteOnARelatedRowsConditionIsRefused()
    {
        var delete = new DeleteCommand { Filter = new FilterExpression { Root = Related() } };

        var translated = await new RestProtocol().Translate(delete, Container(), default, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe("HTTP-21014");
    }
}
