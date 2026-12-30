using Fdw.Results;
using Fdw.Workspace.Management;
using Fdw.Workspace.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Workspace.Management.Tests;

/// <summary>
/// FDW-6830: a session store write or read that was cancelled is not "session save failed" or "session load failed": SaveSession and ResumeSession
/// hand the cancel up whole. Every stand-in is strict.
/// </summary>
public sealed class WorkspaceManagerCancelTests
{
    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task SavingASessionWhoseStoreWriteWasCancelledPassesTheCancelUp()
    {
        var solutionPath = Path.Combine(Path.GetTempPath(), $"FDW_Cancel_{Guid.NewGuid():N}.sln");
        await File.WriteAllTextAsync(solutionPath, string.Empty, TestContext.Current.CancellationToken);
        try
        {
            using var adhoc = new AdhocWorkspace();
            var workspace = new Mock<IRoslynWorkspace>(MockBehavior.Strict);
            workspace.Setup(w => w.CurrentSolution).Returns(adhoc.CurrentSolution);
            workspace.Setup(w => w.Baseline).Returns((Solution?)null);
            workspace.Setup(w => w.ListSnapshots()).Returns([]);
            workspace.Setup(w => w.GetChangesFromBaseline()).Returns(new Dictionary<string, string>());
            var factory = new Mock<IRoslynWorkspaceFactory>(MockBehavior.Strict);
            factory.Setup(f => f.CreateFromSolution(solutionPath, It.IsAny<CancellationToken>())).ReturnsAsync(workspace.Object);
            var store = new Mock<IWorkspaceSessionStore>(MockBehavior.Strict);
            store.Setup(s => s.Save(It.IsAny<WorkspaceSession>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<bool>());
            using var manager = new WorkspaceManager(store.Object, factory.Object, NullLogger<WorkspaceManager>.Instance);
            var loaded = await manager.LoadWorkspace(solutionPath, TestContext.Current.CancellationToken);
            loaded.HasSucceeded(out var loadedValue).ShouldBeTrue();

            var result = await manager.SaveSession(loadedValue, TestContext.Current.CancellationToken);

            ShouldBeCancelled(result.WithoutValue());
        }
        finally
        {
            File.Delete(solutionPath);
        }
    }

    [Fact]
    public async Task ResumingASessionWhoseStoreReadWasCancelledPassesTheCancelUp()
    {
        var sessionId = Guid.NewGuid();
        var store = new Mock<IWorkspaceSessionStore>(MockBehavior.Strict);
        store.Setup(s => s.Load(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<WorkspaceSession>());
        using var manager = new WorkspaceManager(
            store.Object, new Mock<IRoslynWorkspaceFactory>(MockBehavior.Strict).Object, NullLogger<WorkspaceManager>.Instance);

        var result = await manager.ResumeSession(sessionId, TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }
}
