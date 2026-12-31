using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Execution;

namespace Fdw.Services.Etl.Projects.Tests.Execution;

/// <summary>The status tree of a run whose child items cannot be read is a failure, not a tree without children (FDW-10711).</summary>
public sealed class ProjectExecutionStatusReaderTests
{
    private static readonly Guid Run = Guid.Parse("99999999-0000-0000-0000-000000000009");

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AFailedReadOfTheChildrenIsPassedUp()
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Run);
        item.SetupGet(i => i.State).Returns(ExecutionStateTypes.Running);
        var tracker = new Mock<IExecutionTracker>();
        tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        tracker.Setup(t => t.GetChildren(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("the store is down")));

        var tree = await new ProjectExecutionStatusReader(tracker.Object).GetStatusTree(Run, TestContext.Current.CancellationToken);

        tree.IsFailure.ShouldBeTrue();
        tree.CurrentMessage.ShouldBe("the store is down");
    }
}
