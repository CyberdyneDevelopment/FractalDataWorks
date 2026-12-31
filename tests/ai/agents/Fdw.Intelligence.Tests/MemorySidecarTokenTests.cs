using Fdw.Intelligence.Memory;
using Fdw.Intelligence.Orchestration;
using Fdw.Results;

namespace Fdw.Intelligence.Tests;

/// <summary>
/// FDW-7916: the memory sidecar recalls with the caller's own cancellation token, so a caller's cancel reaches the store.
/// FDW-10742: a recall that fails passes up.
/// </summary>
public sealed class MemorySidecarTokenTests
{
    [Fact]
    public async Task ARecallTriggeredByTheStreamReceivesTheCallersToken()
    {
        var store = new Mock<IVectorMemoryStore>();
        store.Setup(s => s.Recall(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<VectorMemoryEntry>>.Succeeded([]));
        var sidecar = new MemorySidecar(store.Object);
        using var caller = new CancellationTokenSource();

        var evaluated = await sidecar.Evaluate("I have deja vu about this migration", caller.Token);

        evaluated.IsNone.ShouldBeTrue();
        store.Verify(s => s.Recall(It.IsAny<string>(), It.IsAny<int>(), caller.Token), Times.Once);
    }

    [Fact]
    public async Task ARecallThatFailsPassesUpAndIsNotAnsweredAsNothingRecalled()
    {
        var store = new Mock<IVectorMemoryStore>();
        store.Setup(s => s.Recall(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the store is down")));

        var evaluated = await new MemorySidecar(store.Object).Evaluate("I have deja vu about this migration", TestContext.Current.CancellationToken);

        evaluated.IsFailure.ShouldBeTrue();
        evaluated.CurrentMessage.ShouldBe("the store is down");
    }
}
